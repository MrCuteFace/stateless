using UnityEngine;
using Stateless.Player;

namespace Stateless.FX
{
    /// <summary>
    /// C17 / P11: soft contact shadow under the player in every form (CHARACTER_PLAN 8, C17). A quad with T_SoftCircle (black) lying 0.02 m above the
    /// first Environment / Puzzle surface found by a 6 m raycast straight down from the player's centre. Diameter 0.9 m Solid / 1.3 m Liquid / 1.0 m Gas,
    /// blended by the presences in PlayerMorph.AppliedFrame (state machine state when there is no PlayerMorph); alpha = 0.45 x total presence x saturate(1 - height / 4),
    /// where height = feet y minus the surface y. Object lives on the child FX/Shadow of the Player prefab; it never touches gameplay.
    /// </summary>
    [DefaultExecutionOrder(150)]
    public class PlayerGroundShadow : MonoBehaviour
    {
        public const float BaseAlpha = 0.45f;
        public const float SolidBaseAlpha = 0.60f;
        public const float Lift = 0.02f;
        public const float RayLength = 6f;
        public const float FalloffHeight = 4f;
        public const float SolidDiameter = 0.9f, LiquidDiameter = 1.3f, GasDiameter = 1.0f;

        [SerializeField] private MeshRenderer quad;

        public float Alpha { get; private set; }
        public float Diameter { get; private set; }
        public float Height { get; private set; }
        public bool HasGround { get; private set; }
        public Vector3 Position => transform.position;

        private Transform _player;
        private PlayerMorph _morph;
        private PlayerStateMachine _machine;
        private PlayerCarry _carry;
        private MaterialPropertyBlock _mpb;
        private int _mask;
        private readonly RaycastHit[] _hits = new RaycastHit[12];
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

        private void Awake()
        {
            _player = transform.root;
            _morph = GetComponentInParent<PlayerMorph>();
            _machine = GetComponentInParent<PlayerStateMachine>();
            _carry = GetComponentInParent<PlayerCarry>();
            if (quad == null) quad = GetComponent<MeshRenderer>();
            _mpb = new MaterialPropertyBlock();
            _mask = LayerMask.GetMask("Environment", "Puzzle");
        }

        private void LateUpdate()
        {
            Vector3 feet = _player.position;
            Vector3 origin = feet + Vector3.up * 0.5f;   // the player's centre (y = feet)

            // Presence blend (diameter) and overall strength.
            float ps, pl, pg;
            if (_morph != null)
            {
                var f = _morph.AppliedFrame;
                ps = f.robot.presence; pl = f.blob.presence; pg = f.cloud.presence;
            }
            else
            {
                var s = _machine != null ? _machine.CurrentState : MatterState.Solid;
                ps = s == MatterState.Solid ? 1f : 0f; pl = s == MatterState.Liquid ? 1f : 0f; pg = s == MatterState.Gas ? 1f : 0f;
            }
            float total = ps + pl + pg;
            Diameter = total > 1e-3f ? (ps * SolidDiameter + pl * LiquidDiameter + pg * GasDiameter) / total : SolidDiameter;
            float strength = Mathf.Clamp01(total);

            // Nearest surface below, ignoring the carried object (it travels with the player).
            HasGround = false;
            Vector3 hitPoint = default, normal = Vector3.up;
            int n = Physics.RaycastNonAlloc(origin, Vector3.down, _hits, RayLength, _mask, QueryTriggerInteraction.Collide);   // triggers only count when they are a ShadowSurface (below)
            float best = float.MaxValue;
            Transform held = _carry != null && _carry.IsHolding ? _carry.Held.transform : null;
            for (int i = 0; i < n; i++)
            {
                var h = _hits[i];
                if (h.collider.isTrigger && h.collider.GetComponent<ShadowSurface>() == null) continue;
                if (h.distance < best && !h.collider.transform.IsChildOf(_player) && (held == null || !h.collider.transform.IsChildOf(held)))
                { best = h.distance; hitPoint = h.point; normal = h.normal; HasGround = true; }
            }

            if (!HasGround)
            {
                Alpha = 0f; Height = RayLength;
                if (quad != null) quad.enabled = false;
                return;
            }

            Height = Mathf.Max(0f, feet.y - hitPoint.y);
            // C19a S1: Solid only gets a stronger shadow (0.45 -> 0.60) so it reads on the dark floor; Liquid/Gas keep 0.45.
            float baseA = Mathf.Lerp(BaseAlpha, SolidBaseAlpha, total > 1e-3f ? ps / total : 1f);
            Alpha = baseA * strength * Mathf.Clamp01(1f - Height / FalloffHeight);

            // Lie on the surface (flat on near-horizontal ground, else follow the normal), 0.02 m off it.
            if (normal.y < 0.8f) normal = Vector3.up;
            transform.SetPositionAndRotation(hitPoint + normal * Lift, Quaternion.LookRotation(-normal, Vector3.forward));
            transform.localScale = new Vector3(Diameter, Diameter, 1f);

            if (quad == null) return;
            quad.enabled = Alpha > 0.003f;
            _mpb.SetColor(BaseColorId, new Color(0f, 0f, 0f, Alpha));
            quad.SetPropertyBlock(_mpb);
        }
    }
}
