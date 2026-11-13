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

        /// <summary>Eye placement on the visor (CHARACTER_PLAN 2.3): bones EyeL/EyeR when the rig has them, else the head bone.</summary>
        public EyeAnchor GetEyeAnchor()
        {
            Init();
            Transform l = null, rr = null, head = null;
            if (_animator != null && _animator.isHuman) head = _animator.GetBoneTransform(HumanBodyBones.Head);
            foreach (var t in GetComponentsInChildren<Transform>(true))
            {
                if (t.name == "EyeL") l = t; else if (t.name == "EyeR") rr = t;
            }
            if (l != null && rr != null)
            {
                Vector3 pos = (l.position + rr.position) * 0.5f;
                return new EyeAnchor { position = pos, rotation = l.rotation, spacing = Vector3.Distance(l.position, rr.position), size = 1f, rimAlpha = 0f, color = Color.white };
            }
            Vector3 p = head != null ? head.position : transform.position + Vector3.up * 1.45f;
            Quaternion q = head != null ? head.rotation : transform.rotation;
            return new EyeAnchor { position = p, rotation = q, spacing = 0.18f, size = 1f, rimAlpha = 0f, color = Color.white };
        }
    }
}
