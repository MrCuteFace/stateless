using UnityEngine;
using UnityEngine.InputSystem;
using Stateless.Player;

namespace Stateless.PlayerTest
{
    /// <summary>
    /// Isolated copy of Stateless.Player.PlayerMotor for retuning movement to a
    /// differently-proportioned character (the generated Kid/Robot rigs) without
    /// touching the shared production script — the real PlayerMotor still drives
    /// JunctionRoom and may be under concurrent edit there.
    ///
    /// One behavioral fix vs. the original: UpdateGroundMovement's along-axis
    /// acceleration was unconditional every tick, with only the softcap easing (11%
    /// of the gap per tick at lambda=6) restraining it — weaker than 42 accel/tick
    /// can add, so holding a direction let speed climb well past maxSpeed toward
    /// hardCap instead of settling at maxSpeed. Fixed by capping the along-axis
    /// accel contribution itself so it never pushes speed past maxSpeed; the
    /// softcap logic still handles genuine external overshoot (e.g. a boost) the
    /// same as before.
    /// </summary>
    [RequireComponent(typeof(Rigidbody))]
    [RequireComponent(typeof(CapsuleCollider))]
    [RequireComponent(typeof(PlayerStateMachineTest))]
    public class PlayerMotorTest : MonoBehaviour
    {
        [Header("Limits (shared across states)")]
        [SerializeField] private float terminalVelocity = -28f;
        [SerializeField] private float hardCapMultiplier = 1.6f;
        [SerializeField] private float softCapLambda = 6f;
        [SerializeField] private float airBrakeFactor = 0.25f;

        [Header("Ground check")]
        [SerializeField] private float groundProbeRadius = 0.3f;
        [SerializeField] private float groundProbeOffset = 0.12f;

        [Header("Slopes")]
        [SerializeField] private float maxSlopeAngle = 50f;
        [SerializeField] private float groundStickSpeed = 0.35f;
        [SerializeField] private float slopeSuspendAfterJump = 0.15f;

        [Header("Jump")]
        [SerializeField] private float jumpLockout = 0.1f;

        private Rigidbody _rb;
        private CapsuleCollider _capsule;
        private PlayerStateMachineTest _stateMachine;
        private readonly Collider[] _groundHits = new Collider[8];
        private Vector3 _groundNormal = Vector3.up;

        private const float PushGraceSeconds = 0.05f;

        private Vector2 _moveInput;
        private bool _jumpQueued;
        private bool _risePressed;
        private float _jumpLockoutTimer;
        private float _pushGraceTimer;
        private float _slopeSuspendTimer;

        public bool IsGrounded { get; private set; }
        public bool IsPushing => _pushGraceTimer > 0f;
        public event System.Action Jumped;

        public void NotifyPushing()
        {
            _pushGraceTimer = PushGraceSeconds;
        }

        private void Awake()
        {
            _rb = GetComponent<Rigidbody>();
            _capsule = GetComponent<CapsuleCollider>();
            _stateMachine = GetComponent<PlayerStateMachineTest>();

            _rb.useGravity = false;
            _rb.constraints = RigidbodyConstraints.FreezeRotation;
            _rb.interpolation = RigidbodyInterpolation.Interpolate;
            _rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
        }

        private void Update()
        {
            var kb = Keyboard.current;
            if (kb == null) return;

            float x = (kb.aKey.isPressed ? 1f : 0f) - (kb.dKey.isPressed ? 1f : 0f);
            float z = (kb.sKey.isPressed ? 1f : 0f) - (kb.wKey.isPressed ? 1f : 0f);
            _moveInput = new Vector2(x, z);

            if (kb.spaceKey.wasPressedThisFrame) _jumpQueued = true;
            _risePressed = kb.spaceKey.isPressed;
        }

        private void FixedUpdate()
        {
            StateTuning t = _stateMachine.CurrentTuning;
            IsGrounded = CheckGrounded();

            if (_jumpLockoutTimer > 0f) _jumpLockoutTimer -= Time.fixedDeltaTime;
            if (_pushGraceTimer > 0f) _pushGraceTimer -= Time.fixedDeltaTime;
            if (_slopeSuspendTimer > 0f) _slopeSuspendTimer -= Time.fixedDeltaTime;

            if (_stateMachine.CurrentState == MatterState.Gas)
                UpdateGasMovement(t, Time.fixedDeltaTime);
            else
                UpdateGroundMovement(t, Time.fixedDeltaTime);
        }

        private void UpdateGroundMovement(StateTuning t, float dt)
        {
            Vector3 v = _rb.linearVelocity;
            Vector2 horizontal = new Vector2(v.x, v.z);

            Vector2 dir = _moveInput.sqrMagnitude > 0f ? _moveInput.normalized : Vector2.zero;
            bool hasInput = dir != Vector2.zero;

            float a = IsGrounded ? t.accel : t.airAccel;

            if (hasInput)
            {
                // Cap the along-axis contribution itself so plain acceleration never
                // pushes speed past maxSpeed — the fix for the overshoot bug.
                float alongBefore = Vector2.Dot(horizontal, dir);
                float accelAdd = a * dt;
                if (alongBefore < t.maxSpeed) accelAdd = Mathf.Min(accelAdd, t.maxSpeed - alongBefore);
                else accelAdd = 0f;
                horizontal += dir * accelAdd;
            }

            float b = IsGrounded ? t.brake : t.brake * airBrakeFactor;
            float decay = Mathf.Exp(-b * dt);

            if (!hasInput)
            {
                horizontal *= decay;
            }
            else
            {
                float along = Vector2.Dot(horizontal, dir);
                Vector2 perpendicular = horizontal - along * dir;
                horizontal = along * dir + perpendicular * decay;
            }

            float speed = horizontal.magnitude;
            float hardCap = t.maxSpeed * hardCapMultiplier;
            if (speed > hardCap)
            {
                horizontal *= hardCap / speed;
                speed = hardCap;
            }
            if (speed > t.maxSpeed)
            {
                float target = Mathf.Lerp(speed, t.maxSpeed, 1f - Mathf.Exp(-softCapLambda * dt));
                horizontal *= target / speed;
            }

            bool jumping = _jumpQueued && IsGrounded && t.jumpVelocity > 0f && _jumpLockoutTimer <= 0f;
            bool onSlope = IsGrounded && !jumping && _slopeSuspendTimer <= 0f
                && _groundNormal.y > Mathf.Cos(maxSlopeAngle * Mathf.Deg2Rad);
            _jumpQueued = false;

            if (onSlope)
            {
                Vector3 flat = new Vector3(horizontal.x, 0f, horizontal.y);
                Vector3 along = Vector3.ProjectOnPlane(flat, _groundNormal);
                if (along.sqrMagnitude > 0.000001f) along = along.normalized * flat.magnitude;

                _rb.linearVelocity = along - _groundNormal * groundStickSpeed;
                return;
            }

            float vy = v.y + t.gravity * dt;
            if (jumping)
            {
                vy = t.jumpVelocity;
                IsGrounded = false;
                _jumpLockoutTimer = jumpLockout;
                _slopeSuspendTimer = slopeSuspendAfterJump;
                Jumped?.Invoke();
            }
            vy = Mathf.Max(vy, terminalVelocity);

            _rb.linearVelocity = new Vector3(horizontal.x, vy, horizontal.y);
        }

        private void UpdateGasMovement(StateTuning t, float dt)
        {
            _jumpQueued = false;

            Vector3 v = _rb.linearVelocity;
            Vector2 dir = _moveInput.sqrMagnitude > 0f ? _moveInput.normalized : Vector2.zero;

            v.x += dir.x * t.accel * dt;
            v.z += dir.y * t.accel * dt;
            v.y += (_risePressed ? t.accel : t.gravity) * dt;

            float dragFactor = Mathf.Exp(-t.drag * dt);
            v *= dragFactor;

            float speed = v.magnitude;
            if (speed > t.maxSpeed)
            {
                v *= t.maxSpeed / speed;
            }

            _rb.linearVelocity = v;
        }

        private bool CheckGrounded()
        {
            Vector3 origin = transform.TransformPoint(
                _capsule.center - Vector3.up * (_capsule.height * 0.5f));
            origin += Vector3.down * groundProbeOffset;

            int count = Physics.OverlapSphereNonAlloc(
                origin, groundProbeRadius, _groundHits, ~0, QueryTriggerInteraction.Ignore);

            bool grounded = false;
            for (int i = 0; i < count; i++)
            {
                if (_groundHits[i].transform.root != transform.root) { grounded = true; break; }
            }

            _groundNormal = Vector3.up;
            if (grounded)
            {
                RaycastHit hit;
                Vector3 castOrigin = origin + Vector3.up * (groundProbeRadius + 0.1f);
                if (Physics.SphereCast(castOrigin, groundProbeRadius * 0.9f, Vector3.down, out hit,
                        groundProbeRadius + 0.4f, ~0, QueryTriggerInteraction.Ignore)
                    && hit.transform.root != transform.root)
                {
                    _groundNormal = hit.normal;
                }
            }
            return grounded;
        }
    }
}
