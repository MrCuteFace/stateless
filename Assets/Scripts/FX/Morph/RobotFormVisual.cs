using UnityEngine;

namespace Stateless.FX
{
    /// <summary>
    /// Applies a <see cref="RobotPose"/> to the Solid form (CHARACTER_PLAN 5.5). All shader properties of 5.6 go through one
    /// MaterialPropertyBlock (harmless on URP Lit). While the robot material is not Stateless/RobotMorph (C07), the pose is also
    /// shown crudely as Visual_Solid.localScale = scale x (1 - 0.7 x dissolve).
    /// </summary>
    public class RobotFormVisual : MonoBehaviour
    {
        public const string MorphShaderName = "Stateless/RobotMorph";
        [SerializeField] private float morphHeight = 1.65f;

        private static readonly int DissolveId = Shader.PropertyToID("_Dissolve");
        private static readonly int AxisId = Shader.PropertyToID("_DissolveAxis");
        private static readonly int EdgeColorId = Shader.PropertyToID("_EdgeColor");
        private static readonly int EdgeWidthId = Shader.PropertyToID("_EdgeWidth");
        private static readonly int SagId = Shader.PropertyToID("_Sag");
        private static readonly int PuffId = Shader.PropertyToID("_Puff");
        private static readonly int OriginId = Shader.PropertyToID("_MorphOrigin");
        private static readonly int HeightId = Shader.PropertyToID("_MorphHeight");
        private static readonly int ScaleId = Shader.PropertyToID("_MorphScale");
        private static readonly int TintId = Shader.PropertyToID("_Tint");
        private static readonly int TintAmountId = Shader.PropertyToID("_TintAmount");

        private Renderer[] _renderers;
        private MaterialPropertyBlock _mpb;
        private Animator _animator;
        private bool _useShader;
        private bool _inited;

        /// <summary>True when the robot material uses the real morph shader (so the scale fallback is off).</summary>
        public bool UsesMorphShader { get { Init(); return _useShader; } }

        private void Init()
        {
            if (_inited) return;
            _inited = true;
            _renderers = GetComponentsInChildren<Renderer>(true);
            _mpb = new MaterialPropertyBlock();
            _animator = GetComponent<Animator>();
            _useShader = false;
            foreach (var r in _renderers)
            {
                var m = r.sharedMaterial;
                if (m != null && m.shader != null && m.shader.name == MorphShaderName) { _useShader = true; break; }
            }
        }

        private void Awake() { Init(); }

        /// <summary>Feet of the player: the parent root (Visual_Solid itself gets floor-snapped).</summary>
        private Vector3 Origin() => (transform.parent != null ? transform.parent.position : transform.position);

        public void Apply(in RobotPose p)
        {
            Init();
            _pose = p;
            var origin = Origin();
            for (int i = 0; i < _renderers.Length; i++)
            {
                var r = _renderers[i];
                if (r == null) continue;
                r.GetPropertyBlock(_mpb);
                _mpb.SetFloat(DissolveId, p.dissolve);
                _mpb.SetFloat(AxisId, p.axis);
                _mpb.SetColor(EdgeColorId, p.edge);
                _mpb.SetFloat(EdgeWidthId, p.edgeWidth);
                _mpb.SetFloat(SagId, p.sag);
                _mpb.SetFloat(PuffId, p.puff);
                _mpb.SetVector(OriginId, new Vector4(origin.x, origin.y, origin.z, 0f));
                _mpb.SetFloat(HeightId, morphHeight);
                _mpb.SetVector(ScaleId, new Vector4(p.scale.x, p.scale.y, p.scale.z, 0f));
                _mpb.SetColor(TintId, p.tint);
                _mpb.SetFloat(TintAmountId, p.tintAmount);
                r.SetPropertyBlock(_mpb);
            }
            if (!_useShader)
            {
                // Crude stand-in until the shader exists: squash/stretch about the feet, shrinking as it dissolves.
                transform.localScale = p.presence > 0.001f ? p.scale * (1f - 0.7f * p.dissolve) : Vector3.one;
            }
        }

        public static string StateFor(MorphId id)
        {
            switch (id)
            {
                case MorphId.SolidToLiquid: return "Morph_Melt";
                case MorphId.SolidToGas: return "Morph_Puff";
                case MorphId.LiquidToSolid: case MorphId.Reform: return "Morph_Rise";
                case MorphId.GasToSolid: return "Morph_Condense";
                default: return null;
            }
        }

        /// <summary>Crossfades the base layer to the morph clip state if the controller has it (C12 adds them); otherwise does nothing.</summary>
        public void PlayClip(MorphId id, float startNormalized, float fade)
        {
            Init();
            string state = StateFor(id);
            if (state == null || _animator == null || !_animator.isActiveAndEnabled || _animator.runtimeAnimatorController == null) return;
            int hash = Animator.StringToHash(state);
            if (!_animator.HasState(0, hash)) return;
            _animator.CrossFadeInFixedTime(hash, fade, 0, Mathf.Clamp01(startNormalized));
        }

        /// <summary>
        /// Distance of the eye plane in front of the EyeL/EyeR bones. The plan says 6 mm, but the visor glass is a dome: measured on the FBX the surface is at
        /// z 0.204-0.210 at x = +-0.09 and 0.221 at the middle (bones at 0.195), so a flat quad 6 mm out is half-buried and the bulge hides the inner edge of both eyes. 0.03 m clears it.
        /// </summary>
        public const float EyeStandoff = 0.030f;
        private RobotPose _pose = new RobotPose { scale = Vector3.one };

        /// <summary>The vertex displacement of RobotMorph.shader (sag, puff, scale about the feet) for one world point, so the eyes ride on the displaced body (the bones do not move with the shader).</summary>
        private Vector3 Displace(Vector3 posWS)
        {
            Vector3 o = Origin();
            Vector3 rel = posWS - o;
            float h = Mathf.Clamp01(rel.y / Mathf.Max(morphHeight, 0.01f));
            float sm = Mathf.Clamp01(h + 0.15f); sm = sm * sm * (3f - 2f * sm);
            rel.y *= 1f - 0.88f * _pose.sag * sm;
            float k = 1f + 1.7f * _pose.sag * (1f - h) + 0.5f * _pose.sag;
            rel.x *= k; rel.z *= k;
            Vector3 d = rel - new Vector3(0f, 0.55f * morphHeight, 0f) + new Vector3(1e-4f, 1e-4f, 1e-4f);
            rel += d.normalized * (_pose.puff * 0.12f);
            rel = Vector3.Scale(rel, _pose.scale);
            return o + rel;
        }

        private Transform _eyeBoneL, _eyeBoneR, _headBone;
        private int _normalAxis = -1;   // 0..5 = +X,-X,+Y,-Y,+Z,-Z of the EyeL bone that points out of the visor (found once, at the first anchor)

        private static Vector3 AxisOf(Transform t, int a)
        {
            switch (a)
            {
                case 0: return t.right; case 1: return -t.right;
                case 2: return t.up; case 3: return -t.up;
                case 4: return t.forward; default: return -t.forward;
            }
        }

        /// <summary>
        /// Eye placement on the visor (CHARACTER_PLAN 2.3): bones EyeL/EyeR when the rig has them (position = their midpoint, 6 mm out of the visor),
        /// else the head bone. rotation.forward = outward visor normal (the bone axis that points where the robot looks), rotation.up = world-up side of the head.
        /// </summary>
        public EyeAnchor GetEyeAnchor()
        {
            Init();
            if (_eyeBoneL == null)
            {
                if (_animator != null && _animator.isHuman) _headBone = _animator.GetBoneTransform(HumanBodyBones.Head);
                foreach (var t in GetComponentsInChildren<Transform>(true))
                {
                    if (t.name == "EyeL") _eyeBoneL = t; else if (t.name == "EyeR") _eyeBoneR = t;
                }
            }
            if (_eyeBoneL != null && _eyeBoneR != null)
            {
                Transform l = _eyeBoneL;
                if (_normalAxis < 0)
                {
                    // the bone axis that best matches the way the robot faces (done once; the head only turns +-30 deg from this)
                    Vector3 fwd = transform.forward; int best = 0; float bd = -2f;
                    for (int a = 0; a < 6; a++) { float d = Vector3.Dot(AxisOf(l, a), fwd); if (d > bd) { bd = d; best = a; } }
                    _normalAxis = best;
                }
                Vector3 n = AxisOf(l, _normalAxis);
                Vector3 pos = Displace((l.position + _eyeBoneR.position) * 0.5f + n * EyeStandoff);
                Vector3 up = Vector3.up - n * Vector3.Dot(Vector3.up, n);
                if (_headBone != null) up = _headBone.up - n * Vector3.Dot(_headBone.up, n);
                if (up.sqrMagnitude < 1e-4f) up = Vector3.up;
                return new EyeAnchor
                {
                    position = pos, rotation = Quaternion.LookRotation(n, up), spacing = Vector3.Distance(l.position, _eyeBoneR.position),
                    size = 1f, rimAlpha = 0f, color = Color.white,
                };
            }
            Vector3 p = _headBone != null ? _headBone.position : transform.position + Vector3.up * 1.45f;
            Quaternion q = Quaternion.LookRotation(transform.forward, Vector3.up);
            return new EyeAnchor { position = p + transform.forward * 0.19f, rotation = q, spacing = 0.18f, size = 1f, rimAlpha = 0f, color = Color.white };
        }
    }
}
