using UnityEngine;
using Stateless.Player;

namespace Stateless.FX
{
    /// <summary>
    /// Drives the Liquid puddle (PLAN 5.6): yaw follows horizontal velocity, the blob stretches along
    /// its travel direction and squashes in height with speed, wobbles at idle, and turns into a
    /// teardrop while falling. Scales are sprung (underdamped) so the puddle jiggles when the motion
    /// changes instead of snapping.
    /// </summary>
    public class LiquidVisual : MonoBehaviour
    {
        [SerializeField] private Transform blob;
        [SerializeField] private float yawRate = 12f;
        [SerializeField] private float speedForFullStretch = 14f;
        [SerializeField] private float wobbleAmount = 0.04f;
        [SerializeField] private float wobbleHz = 0.8f;
        [SerializeField] private float fallEaseRate = 14f;
        [Tooltip("Spring stiffness / damping of the jelly response.")]
        [SerializeField] private float spring = 160f;
        [SerializeField] private float damping = 9f;
        [Tooltip("Uniform base scale of the blob mesh.")]
        [SerializeField] private float baseScale = 0.95f;
        [Tooltip("One-particle bubble for the idle blorp (built by PlayerBuilder).")]
        [SerializeField] private ParticleSystem bubble;
        [Tooltip("Eye spring (CHARACTER_PLAN 2.3): stiffness / damping, and how much of the body's acceleration the eyes feel.")]
        [SerializeField] private float eyeSpring = 120f;
        [SerializeField] private float eyeDamping = 14f;
        [SerializeField] private float eyeInertia = 0.15f;

        private Rigidbody _rb;
        private PlayerMotor _motor;
        private Vector3 _scale = Vector3.one;     // x across, y up, z along
        private Vector3 _scaleVel;
        private float _fall;                      // 0..1 teardrop blend
        private float _yaw;
        private Vector3 _prevVel;
        private float _kick;
        private Bounds _meshBounds = new Bounds(Vector3.zero, Vector3.one);   // blob mesh bounds in blob-local space (H and R come from these)
        private float _baseAlpha = 0.82f;
        private float _morphAlpha = 1f;
        private float _blorpTimer = 6f;
        private Vector3 _eyeOff, _eyeVel;          // sprung eye offset (world), relative to the unsprung anchor
        private bool _eyeLive;

        /// <summary>Raised when the idle blorp fires (PlayerEyes blinks on it).</summary>
        public event System.Action Blorped;
        public ParticleSystem Bubble { get { return bubble; } }

        // Morph layer (PlayerMorph writes these through ApplyMorph; the spring scale is multiplied by them).
        private Vector3 _morphScale = Vector3.one;
        private float _morphLift;
        private Vector3 _blobBasePos;
        private Renderer _blobRenderer;
        private Color _baseColor = Color.white;
        private MaterialPropertyBlock _mpb;
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int AlphaId = Shader.PropertyToID("_Alpha");
        private static readonly int BoilId = Shader.PropertyToID("_Boil");
        private static readonly int EvapId = Shader.PropertyToID("_Evap");
        private static readonly int TintId = Shader.PropertyToID("_Tint");
        private static readonly int TintAmountId = Shader.PropertyToID("_TintAmount");

        private void Awake() { Init(); }

        private bool _inited;
        private void Init()
        {
            if (_inited) return;
            _inited = true;
            _rb = GetComponentInParent<Rigidbody>();
            _motor = GetComponentInParent<PlayerMotor>();
            if (blob == null && transform.childCount > 0) blob = transform.GetChild(0);
            if (blob != null)
            {
                _blobBasePos = blob.localPosition;
                _blobRenderer = blob.GetComponent<Renderer>();
                if (_blobRenderer != null && _blobRenderer.sharedMaterial != null)
                {
                    var m = _blobRenderer.sharedMaterial;
                    if (m.HasProperty(BaseColorId)) _baseColor = m.GetColor(BaseColorId);
                    if (m.HasProperty(AlphaId)) _baseAlpha = m.GetFloat(AlphaId);
                }
                var mf = blob.GetComponent<MeshFilter>();
                if (mf != null && mf.sharedMesh != null) _meshBounds = mf.sharedMesh.bounds;
            }
            _mpb = new MaterialPropertyBlock();
        }

        /// <summary>
        /// CHARACTER_PLAN 5.5. Final blob scale = spring scale x p.scale, local y += p.lift, material alpha = base alpha x p.alpha.
        /// _Alpha (material alpha x pose alpha) / _Boil / _Evap / _Tint / _TintAmount drive Stateless/LiquidBlob through a MaterialPropertyBlock.
        /// </summary>
        public void ApplyMorph(in BlobPose p)
        {
            Init();
            _morphScale = p.scale;
            _morphLift = p.lift;
            if (blob != null)
            {
                blob.localScale = Vector3.Scale(_scale * baseScale, _morphScale);
                blob.localPosition = _blobBasePos + Vector3.up * _morphLift;
            }
            if (_blobRenderer != null)
            {
                _morphAlpha = p.alpha;
                _blobRenderer.GetPropertyBlock(_mpb);
                _mpb.SetFloat(AlphaId, _baseAlpha * p.alpha);
                _mpb.SetFloat(BoilId, p.boil);
                _mpb.SetFloat(EvapId, p.evap);
                _mpb.SetColor(TintId, p.tint);
                _mpb.SetFloat(TintAmountId, p.tintAmount);
                _blobRenderer.SetPropertyBlock(_mpb);
                // C15: an absent blob (alpha ~0) still drew its fresnel rim as a ghost dome at 0.3 scale (G->L cells 2-3); hide the renderer instead.
                _blobRenderer.enabled = p.alpha > 0.004f;
            }
        }

        /// <summary>Adds a velocity to the jelly spring (the splat rebound).</summary>
        public void KickSpring(Vector3 velocity) { _scaleVel += velocity; }

        /// <summary>
        /// Eye placement on the blob's upper front (CHARACTER_PLAN 2.3): blob-local (0, 0.86 H, 0.28 R), H = current world height and R = current
        /// half-length of the blob (mesh bounds x current scale). While the visual runs, the position rides a spring (stiffness 120, damping 14)
        /// driven by the body's acceleration, so the eyes jiggle and overshoot forward when the blob stops.
        /// </summary>
        public EyeAnchor GetEyeAnchor()
        {
            Init();
            Vector3 yawFwd = Quaternion.Euler(0f, _yaw, 0f) * Vector3.forward;
            Vector3 pos;
            if (blob != null)
            {
                var b = _meshBounds;
                var local = new Vector3(b.center.x, b.min.y + 0.86f * b.size.y, b.center.z + 0.28f * b.extents.z);
                pos = blob.TransformPoint(local);
            }
            else pos = transform.position + Vector3.up * (0.5f + _morphLift) + yawFwd * 0.1f;
            if (_eyeLive) pos += _eyeOff;
            var normal = (Vector3.up * 0.8f + yawFwd * 0.6f).normalized;
            return new EyeAnchor { position = pos, rotation = Quaternion.LookRotation(normal, yawFwd), spacing = 0.20f, size = 1.25f, rimAlpha = 0.75f, color = Color.white };
        }

        /// <summary>Idle blorp (CHARACTER_PLAN 2.4): a bubble rises 0.2 m and pops, the spring gets a +0.6 m/s kick on Y, listeners (eyes) blink.</summary>
        public void Blorp()
        {
            Init();
            _scaleVel.y += 0.6f;
            if (bubble != null && blob != null)
            {
                var b = _meshBounds;
                Vector3 top = blob.TransformPoint(new Vector3(b.center.x, b.max.y, b.center.z));
                var ep = new ParticleSystem.EmitParams { position = top, velocity = Vector3.up * 0.4f, applyShapeToPosition = false };
                bubble.Emit(ep, 1);
            }
            var h = Blorped; if (h != null) h();
        }

        private void OnEnable()
        {
            _scale = new Vector3(1f, 1f, 1f); _scaleVel = Vector3.zero; _fall = 0f;
            if (blob != null) blob.localScale = Vector3.Scale(Vector3.one * baseScale, _morphScale);
            _eyeOff = Vector3.zero; _eyeVel = Vector3.zero; _eyeLive = false;
            _blorpTimer = Random.Range(5f, 8f);
        }

        private void Update()
        {
            if (blob == null) return;
            float dt = Mathf.Min(Time.deltaTime, 0.05f);
            Vector3 v = _rb != null ? _rb.linearVelocity : Vector3.zero;
            Vector3 h = new Vector3(v.x, 0f, v.z);
            float speed = h.magnitude;

            if (speed > 0.3f)
            {
                float target = Mathf.Atan2(h.x, h.z) * Mathf.Rad2Deg;
                _yaw = Mathf.LerpAngle(_yaw, target, 1f - Mathf.Exp(-yawRate * dt));
            }
            blob.localRotation = Quaternion.Euler(0f, _yaw, 0f);

            float s = Mathf.Clamp01(speed / speedForFullStretch);
            Vector3 target3 = new Vector3(1f - 0.18f * s, 1f - 0.20f * s, 1f + 0.45f * s);
            target3.y *= 1f + wobbleAmount * Mathf.Sin(2f * Mathf.PI * wobbleHz * Time.time);
            // Acceleration pushes the target: speeding up elongates and flattens, braking bulges (then the spring overshoots = jiggle).
            Vector3 acc = (v - _prevVel) / Mathf.Max(dt, 0.0001f);
            _prevVel = v;
            float along = Vector3.Dot(new Vector3(acc.x, 0f, acc.z), Quaternion.Euler(0f, _yaw, 0f) * Vector3.forward);
            _kick = Mathf.Lerp(_kick, Mathf.Clamp(along * 0.003f, -0.3f, 0.3f), 1f - Mathf.Exp(-10f * dt));
            float kick = _kick;
            target3.z += kick; target3.y -= kick * 0.5f; target3.x -= kick * 0.3f;
            // Subtle counter-wobble across so the volume feels conserved.
            target3.x *= 1f - 0.5f * wobbleAmount * Mathf.Sin(2f * Mathf.PI * wobbleHz * Time.time);

            bool airborne = _motor != null && !_motor.IsGrounded;
            float fallTarget = airborne && v.y < -1f ? 1f : 0f;
            _fall = Mathf.MoveTowards(_fall, fallTarget, fallEaseRate * dt);
            Vector3 tear = new Vector3(0.7f, 1.5f, 0.7f);
            target3 = Vector3.Lerp(target3, tear, _fall);

            Vector3 force = (target3 - _scale) * spring - _scaleVel * damping;
            _scaleVel += force * dt;
            _scale += _scaleVel * dt;
            _scale = Vector3.Max(_scale, Vector3.one * 0.3f);
            blob.localScale = Vector3.Scale(_scale * baseScale, _morphScale);
            blob.localPosition = _blobBasePos + Vector3.up * _morphLift;

            // Eye spring: driven by -acceleration (so a constant speed costs nothing and a stop makes the eyes overshoot forward).
            Vector3 a = acc; if (a.sqrMagnitude > 90000f) a = a.normalized * 300f;
            _eyeVel += (-eyeSpring * _eyeOff - eyeDamping * _eyeVel - a * eyeInertia) * dt;
            _eyeOff += _eyeVel * dt;
            if (_eyeOff.magnitude > 0.12f) _eyeOff = _eyeOff.normalized * 0.12f;
            _eyeLive = true;

            // Idle blorp every 5-8 s while resting on the ground.
            bool idle = speed < 0.5f && !airborne && _morphAlpha > 0.95f && _morphLift < 0.01f;
            if (idle)
            {
                _blorpTimer -= dt;
                if (_blorpTimer <= 0f) { Blorp(); _blorpTimer = Random.Range(5f, 8f); }
            }
        }
    }
}
