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

        private Rigidbody _rb;
        private PlayerMotor _motor;
        private Vector3 _scale = Vector3.one;     // x across, y up, z along
        private Vector3 _scaleVel;
        private float _fall;                      // 0..1 teardrop blend
        private float _yaw;
        private Vector3 _prevVel;
        private float _kick;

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
                if (_blobRenderer != null && _blobRenderer.sharedMaterial != null && _blobRenderer.sharedMaterial.HasProperty(BaseColorId))
                    _baseColor = _blobRenderer.sharedMaterial.GetColor(BaseColorId);
            }
            _mpb = new MaterialPropertyBlock();
        }

        /// <summary>
        /// CHARACTER_PLAN 5.5. Final blob scale = spring scale x p.scale, local y += p.lift, material alpha = base alpha x p.alpha.
        /// The shader properties _Alpha/_Boil/_Evap/_Tint/_TintAmount are written too (ignored until C08 swaps the shader in).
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
                _blobRenderer.GetPropertyBlock(_mpb);
                var c = _baseColor; c.a *= p.alpha;
                _mpb.SetColor(BaseColorId, c);
                _mpb.SetFloat(AlphaId, p.alpha);
                _mpb.SetFloat(BoilId, p.boil);
                _mpb.SetFloat(EvapId, p.evap);
                _mpb.SetColor(TintId, p.tint);
                _mpb.SetFloat(TintAmountId, p.tintAmount);
                _blobRenderer.SetPropertyBlock(_mpb);
            }
        }

        /// <summary>Adds a velocity to the jelly spring (the splat rebound).</summary>
        public void KickSpring(Vector3 velocity) { _scaleVel += velocity; }

        /// <summary>Eye placement on the blob's upper front (CHARACTER_PLAN 2.3): blob-local (0, 0.86 H, 0.28 R).</summary>
        public EyeAnchor GetEyeAnchor()
        {
            Transform t = blob != null ? blob : transform;
            Vector3 s = blob != null ? blob.localScale : Vector3.one;
            float h = s.y * 1.1f, r = s.z * 0.55f;
            var fwd = Quaternion.Euler(0f, _yaw, 0f) * Vector3.forward;
            Vector3 pos = transform.position + Vector3.up * (h * 0.86f + _morphLift) + fwd * (0.28f * r);
            var normal = (Vector3.up * 0.8f + fwd * 0.6f).normalized;
            return new EyeAnchor { position = pos, rotation = Quaternion.LookRotation(normal, fwd), spacing = 0.20f, size = 1.25f, rimAlpha = 0.75f, color = Color.white };
        }

        private void OnEnable()
        {
            _scale = new Vector3(1f, 1f, 1f); _scaleVel = Vector3.zero; _fall = 0f;
            if (blob != null) blob.localScale = Vector3.Scale(Vector3.one * baseScale, _morphScale);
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
        }
    }
}
