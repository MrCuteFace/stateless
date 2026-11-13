using UnityEngine;
using Stateless.World;

namespace Stateless.Player
{
    /// <summary>
    /// Senses a pushable crate BEFORE contact (CHARACTER_PLAN 4.1) and produces blended values the visual uses for the arm pose
    /// (Brace), the drive pose and lean (Effort), and hand IK (Reach + hand targets). Cosmetic only: never touches physics.
    /// Lives on Visual_Solid; SolidVisualController reads it.
    /// </summary>
    public class PushAssist : MonoBehaviour
    {
        [Header("Sensing")]
        [SerializeField] private float castHeight = 0.9f;
        [SerializeField] private float castRadius = 0.25f;
        [SerializeField] private float castDistance = 2.8f;
        [SerializeField] private float minDot = 0.8f;
        [SerializeField] private float braceGap = 0.9f;
        [SerializeField] private float braceTtc = 0.30f;
        [SerializeField] private float pressGap = 0.06f;
        [SerializeField] private float holdTime = 0.08f;

        [Header("Blend timing")]
        [SerializeField] private float braceRise = 0.12f;
        [SerializeField] private float braceFall = 0.10f;
        [SerializeField] private float effortSmooth = 0.08f;
        [SerializeField] private float reachRate = 12f;
        [SerializeField] private float reachFarGap = 0.60f;
        [SerializeField] private float reachNearGap = 0.25f;

        [Header("Hands")]
        [SerializeField] private float handHeight = 1.0f;
        [SerializeField] private float handSpread = 0.19f;
        [SerializeField] private float faceOffset = 0.02f;
        [SerializeField] private float topMargin = 0.15f;
        [SerializeField] private float edgeMargin = 0.12f;

        public float Brace { get; private set; }
        public float Effort { get; private set; }
        public float Reach { get; private set; }
        public bool HasTarget { get; private set; }
        public Vector3 FaceNormal { get; private set; }
        public float Gap { get; private set; }
        public Vector3 LeftHandTarget { get; private set; }
        public Vector3 RightHandTarget { get; private set; }
        public float CrateSpeedAlongAxis { get; private set; }
        /// <summary>Player's right when facing the crate (valid while HasTarget).</summary>
        public Vector3 FaceRight { get; private set; }

        private PlayerMotor _motor;
        private PlayerStateMachine _sm;
        private PlayerCarry _carry;
        private Rigidbody _rb;
        private Transform _body;
        private float _capsuleRadius = 0.3f;
        private float _effortVel;
        private float _holdTimer;
        private bool _targetBrace;
        private bool _pressing;
        private readonly RaycastHit[] _hits = new RaycastHit[16];

        private void Awake()
        {
            _motor = GetComponentInParent<PlayerMotor>();
            _sm = GetComponentInParent<PlayerStateMachine>();
            _carry = GetComponentInParent<PlayerCarry>();
            _rb = GetComponentInParent<Rigidbody>();
            _body = _motor != null ? _motor.transform : transform;
            var cc = _body.GetComponent<CapsuleCollider>();
            if (cc != null) _capsuleRadius = cc.radius;
        }

        private void OnDisable() { Brace = Effort = Reach = 0f; HasTarget = false; }

        private static Vector3 Snap(Vector3 d)
        {
            d.y = 0f;
            if (d.sqrMagnitude < 1e-4f) return Vector3.zero;
            return Mathf.Abs(d.x) >= Mathf.Abs(d.z) ? new Vector3(Mathf.Sign(d.x), 0f, 0f) : new Vector3(0f, 0f, Mathf.Sign(d.z));
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            bool active = _motor != null && _sm != null && _sm.CurrentState == MatterState.Solid && _motor.IsGrounded
                          && !(_carry != null && _carry.IsHolding);
            Vector2 mi = active ? _motor.MoveInput : Vector2.zero;
            bool haveInput = mi.sqrMagnitude > 0.01f;

            bool found = false;
            Collider col = null;
            Vector3 n = Vector3.zero;
            float hitDist = 0f;
            Vector3 feet = _body.position;

            if (active && haveInput)
            {
                Vector3 dir = new Vector3(mi.x, 0f, mi.y).normalized;
                Vector3 origin = feet + Vector3.up * castHeight;
                int cnt = Physics.SphereCastNonAlloc(origin, castRadius, dir, _hits, castDistance, ~0, QueryTriggerInteraction.Ignore);
                float best = float.MaxValue, occluder = float.MaxValue;
                for (int i = 0; i < cnt; i++)
                {
                    var h = _hits[i];
                    if (h.collider.transform.root == _body.root) continue;
                    var crate = h.collider.GetComponentInParent<PushableCrate>();
                    if (crate == null) { if (h.distance < occluder) occluder = h.distance; continue; }
                    if (h.distance >= best) continue;
                    Vector3 hn = h.distance < 0.001f ? origin - h.collider.ClosestPoint(origin) : h.normal;
                    Vector3 sn = Snap(hn);
                    if (sn == Vector3.zero) continue;
                    if (Vector3.Dot(dir, -sn) < minDot) continue;
                    best = h.distance; col = h.collider; n = sn; hitDist = h.distance; found = true;
                }
                if (found && occluder < best - 0.01f) found = false;
            }

            if (found)
            {
                Vector3 vel = _rb != null ? _rb.linearVelocity : Vector3.zero;
                float gap = Mathf.Max(0f, hitDist + castRadius - _capsuleRadius);
                float closing = Mathf.Max(0f, Vector3.Dot(vel, -n));
                float ttc = gap / Mathf.Max(closing, 0.5f);
                _targetBrace = gap < braceGap || ttc < braceTtc;
                _pressing = gap < pressGap || _motor.IsPushing;
                HasTarget = true;
                FaceNormal = n;
                Gap = gap;
                _holdTimer = holdTime;
                var crateRb = col.attachedRigidbody;
                CrateSpeedAlongAxis = crateRb != null ? Mathf.Max(0f, Vector3.Dot(crateRb.linearVelocity, -n)) : 0f;
                ComputeHands(col, n, feet);
            }
            else if (HasTarget && haveInput && _holdTimer > 0f)
            {
                _holdTimer -= dt;   // brief hold against raycast flicker
            }
            else
            {
                HasTarget = false;
                _targetBrace = false;
                _pressing = _pressing && active && _motor.IsPushing;
                CrateSpeedAlongAxis = 0f;
            }

            if (!active || (!HasTarget && !haveInput)) { _targetBrace = false; _pressing = false; }

            Brace = Mathf.MoveTowards(Brace, _targetBrace ? 1f : 0f, dt / (_targetBrace ? braceRise : braceFall));
            Effort = Mathf.SmoothDamp(Effort, _pressing && _targetBrace ? 1f : 0f, ref _effortVel, effortSmooth);
            if (Effort < 0.001f && !_pressing) Effort = 0f;
            float reachTarget = 0f;
            if (HasTarget && _targetBrace)
            {
                float t = Mathf.Clamp01((reachFarGap - Gap) / Mathf.Max(0.01f, reachFarGap - reachNearGap));
                reachTarget = Brace * (t * t * (3f - 2f * t));
            }
            Reach = Mathf.MoveTowards(Reach, reachTarget, reachRate * dt);
        }

        private void ComputeHands(Collider col, Vector3 n, Vector3 feet)
        {
            Vector3 up = Vector3.up;
            Vector3 r = Vector3.Cross(up, -n).normalized;
            FaceRight = r;
            Vector3 want = feet + up * handHeight;
            Vector3 p = col.ClosestPoint(want);
            Bounds b = col.bounds;
            // Face plane: the box face whose outward normal is n.
            Vector3 q = p - n * (Vector3.Dot(n, p) - Vector3.Dot(n, ExtremeAlong(b, n)));
            // Clamp lateral centre so both hands stay inside the side edges, and height below the top edge.
            float lat = Vector3.Dot(q - b.center, r);
            float halfLat = Mathf.Abs(r.x) > 0.5f ? b.extents.x : b.extents.z;
            float maxLat = Mathf.Max(0f, halfLat - edgeMargin - handSpread);
            q += r * (Mathf.Clamp(lat, -maxLat, maxLat) - lat);
            q.y = Mathf.Min(feet.y + handHeight, b.max.y - topMargin);
            LeftHandTarget = q - r * handSpread + n * faceOffset;
            RightHandTarget = q + r * handSpread + n * faceOffset;
        }

        private static Vector3 ExtremeAlong(Bounds b, Vector3 n)
        {
            return b.center + new Vector3(n.x * b.extents.x, 0f, n.z * b.extents.z);
        }
    }
}
