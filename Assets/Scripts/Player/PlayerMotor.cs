using UnityEngine;
using UnityEngine.InputSystem;

namespace Stateless.Player
{
    /// <summary>
    /// Rigidbody ground movement, ported from the three.js prototype's per-state
    /// tuning (prototype/js/player.js, TUNE + the ground branch of Player.update).
    /// Per-state values (gravity/accel/maxSpeed/...) live on PlayerStateMachine and
    /// are read fresh every tick, so switching state changes movement immediately.
    ///
    /// Input is world-axis, not camera-relative: the follow camera holds a fixed yaw
    /// looking north (-z), so screen direction and world direction stay aligned.
    /// W = -z, S = +z, A = -x, D = +x.
    ///
    /// Solid/Liquid use the grounded/falling branch below. Gas uses a separate
    /// omni-directional branch (player.js:194-207) with one deliberate deviation from
    /// the prototype: instead of permanent buoyancy, Gas rises only while Space is
    /// held and sinks gently on release.
    /// </summary>
    [RequireComponent(typeof(Rigidbody))]
    [RequireComponent(typeof(CapsuleCollider))]
    [RequireComponent(typeof(PlayerStateMachine))]
    public class PlayerMotor : MonoBehaviour
    {
        [Header("Limits (shared across states)")]
        [Tooltip("Terminal fall speed (player.js clamps vel.y to -28).")]
        [SerializeField] private float terminalVelocity = -28f;
        [Tooltip("Hard ceiling as a multiple of maxSpeed; external forces may push up to here.")]
        [SerializeField] private float hardCapMultiplier = 1.6f;
        [Tooltip("How fast speed above maxSpeed bleeds back down (player.js uses 6).")]
        [SerializeField] private float softCapLambda = 6f;
        [Tooltip("Fraction of ground braking that still applies mid-air.")]
        [SerializeField] private float airBrakeFactor = 0.25f;

        [Header("Ground check")]
        [SerializeField] private float groundProbeRadius = 0.3f;
        [SerializeField] private float groundProbeOffset = 0.12f;

        [Header("Slopes")]
        [Tooltip("Steepest ground still treated as walkable. Anything above this is a wall, and gravity takes over.")]
        [SerializeField] private float maxSlopeAngle = 50f;
        [Tooltip("Constant speed the player is pressed into the ground along its normal. Keep this small: PhysX turns it into a normal impulse, and Coulomb friction may then cancel up to (friction * stick) of horizontal speed per tick. Exceed accel * fixedDeltaTime and the player cannot move at all.")]
        [SerializeField] private float groundStickSpeed = 0.35f;
        [Tooltip("How long after a jump the ground stick stays off. Must outlast the few ticks it takes to rise clear of the ground probe, or the stick cancels the launch. Independent of jumpLockout, which is an animation concern.")]
        [SerializeField] private float slopeSuspendAfterJump = 0.15f;

        [Header("Jump")]
        [Tooltip("Minimum time after a jump before another jump can launch. Keeps rapid re-jumps from cutting off/retriggering the jump animation.")]
        [SerializeField] private float jumpLockout = 0.1f;

        private Rigidbody _rb;
        private CapsuleCollider _capsule;
        private PlayerStateMachine _stateMachine;
        private readonly Collider[] _groundHits = new Collider[8];
        private Vector3 _groundNormal = Vector3.up;

        /// <summary>How long IsPushing stays true after the last NotifyPushing() call — just over one FixedUpdate tick, so it reads continuously true while PushableCrate keeps reporting contact every physics step.</summary>
        private const float PushGraceSeconds = 0.05f;

        private Vector2 _moveInput;
        private bool _jumpQueued;
        private bool _risePressed;
        private float _jumpLockoutTimer;
        private float _pushGraceTimer;
        private float _slopeSuspendTimer;
        private float _pushMaxSpeed = float.PositiveInfinity, _pushAccel = float.PositiveInfinity, _pushCmd = -1f;
        /// <summary>How fast speed above the push cap is shed when a crate is first hit (m/s^2).</summary>
        private const float PushOverCapDecel = 40f;

        public bool IsGrounded { get; private set; }
        public Vector2 MoveInput => _moveInput;

        private Vector3 _externalAccel;
        private bool _hasOverride;
        private Vector2 _overrideDir;
        private bool _overrideRise;
        private bool _wasGrounded;
        private float _prevVy;

        public bool InputEnabled { get; set; } = true;
        public Vector3 Velocity => _rb != null ? _rb.linearVelocity : Vector3.zero;

        /// <summary>Downward speed (positive) on the tick IsGrounded becomes true.</summary>
        public event System.Action<float> Landed;

        /// <summary>Accumulates; consumed and cleared once per FixedUpdate. Applies in Gas only.</summary>
        public void AddExternalAcceleration(Vector3 worldAccel) { _externalAccel += worldAccel; }

        /// <summary>worldDirXZ = (world x, world z). Replaces keyboard move/rise until cleared.</summary>
        public void SetInputOverride(Vector2 worldDirXZ, bool rise)
        {
            _hasOverride = true;
            _overrideDir = worldDirXZ.sqrMagnitude > 1f ? worldDirXZ.normalized : worldDirXZ;
            _overrideRise = rise;
        }

        public void ClearInputOverride()
        {
            _hasOverride = false;
            _overrideDir = Vector2.zero;
            _overrideRise = false;
        }

        public void QueueJump() { _jumpQueued = true; }

        public void Teleport(Vector3 worldPosition)
        {
            if (_rb == null) _rb = GetComponent<Rigidbody>();
            _rb.linearVelocity = Vector3.zero;
            _rb.angularVelocity = Vector3.zero;
            _rb.position = worldPosition;
            transform.position = worldPosition;
            _prevVy = 0f;
            _wasGrounded = false;
        }

        /// <summary>True while a PushableCrate reported contact within the last physics step. Purely cosmetic — drives SolidVisualController's Pushing animator bool.</summary>
        public bool IsPushing => _pushGraceTimer > 0f;

        /// <summary>Fired the instant a grounded jump actually launches (not on a queued-but-refused press). Purely for cosmetic hooks like SolidVisualController's Jump trigger.</summary>
        public event System.Action Jumped;

        /// <summary>Called by PushableCrate every physics step it applies a push force against this player.</summary>
        /// <summary>Commanded push speed along the input while a heavy push is running (m/s); negative when not pushing. PushableCrate drives the crate to this.</summary>
        public float PushCommandSpeed => IsPushing ? _pushCmd : -1f;

        public void NotifyPushing() { NotifyPushing(float.PositiveInfinity, float.PositiveInfinity); }

        /// <summary>
        /// Called by a crate every physics step it is being pushed. While the grace timer runs the motor is "heavy":
        /// ground speed is capped at <paramref name="maxSpeed"/> and acceleration limited to <paramref name="accel"/>,
        /// so a push reads as effort and the Walk clip's cadence matches the crate (CHARACTER_PLAN 4.1 / C04).
        /// </summary>
        public void NotifyPushing(float maxSpeed, float accel)
        {
            _pushGraceTimer = PushGraceSeconds;
            _pushMaxSpeed = maxSpeed;
            _pushAccel = accel;
        }


        private void Awake()
        {
            _rb = GetComponent<Rigidbody>();
            _capsule = GetComponent<CapsuleCollider>();
            _stateMachine = GetComponent<PlayerStateMachine>();

            // The motor integrates its own gravity so per-state pull can differ.
            _rb.useGravity = false;
            // Rotation is driven by the visual root, never by physics torque.
            _rb.constraints = RigidbodyConstraints.FreezeRotation;
            _rb.interpolation = RigidbodyInterpolation.Interpolate;
            _rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
        }

        private void Update()
        {
            if (_hasOverride)
            {
                _moveInput = _overrideDir;
                _risePressed = _overrideRise;
                return;
            }
            if (!InputEnabled)
            {
                _moveInput = Vector2.zero;
                _risePressed = false;
                _jumpQueued = false;
                return;
            }

            var kb = Keyboard.current;
            if (kb == null) return;

            // Negated vs. a literal d-a port: Unity is left-handed, so with this
            // camera's fixed yaw (looking toward -z), screen-right is world -x, not
            // +x, unlike the three.js prototype's right-handed convention. W/S (z)
            // aren't affected — only left/right flips under the handedness swap.
            float x = (kb.aKey.isPressed ? 1f : 0f) - (kb.dKey.isPressed ? 1f : 0f);
            float z = (kb.sKey.isPressed ? 1f : 0f) - (kb.wKey.isPressed ? 1f : 0f);
            _moveInput = new Vector2(x, z);

            // Latch the press here so a jump between physics ticks is never dropped.
            if (kb.spaceKey.wasPressedThisFrame) _jumpQueued = true;
            _risePressed = kb.spaceKey.isPressed;
        }

private void FixedUpdate()
        {
            StateTuning t = _stateMachine.CurrentTuning;
            IsGrounded = CheckGrounded();
            if (IsGrounded && !_wasGrounded && _prevVy < 0f) Landed?.Invoke(-_prevVy);
            _wasGrounded = IsGrounded;

            if (_jumpLockoutTimer > 0f) _jumpLockoutTimer -= Time.fixedDeltaTime;
            if (_pushGraceTimer > 0f) _pushGraceTimer -= Time.fixedDeltaTime;
            if (_slopeSuspendTimer > 0f) _slopeSuspendTimer -= Time.fixedDeltaTime;

            if (_stateMachine.CurrentState == MatterState.Gas)
                UpdateGasMovement(t, Time.fixedDeltaTime);
            else
                UpdateGroundMovement(t, Time.fixedDeltaTime);

            _externalAccel = Vector3.zero;
            _prevVy = _rb.linearVelocity.y;
        }

private void UpdateGroundMovement(StateTuning t, float dt)
        {
            Vector3 v = _rb.linearVelocity;
            Vector2 horizontal = new Vector2(v.x, v.z);

            // Normalised input direction; zero when idle.
            Vector2 dir = _moveInput.sqrMagnitude > 0f ? _moveInput.normalized : Vector2.zero;
            bool hasInput = dir != Vector2.zero;

            bool heavyPush = IsPushing && IsGrounded && _stateMachine.CurrentState == MatterState.Solid && _pushMaxSpeed < 1000f;
            float a = IsGrounded ? t.accel : t.airAccel;
            Vector2 preAccelHorizontal = horizontal;
            horizontal += dir * (a * dt);

            // Exponential braking — frame-rate independent, unlike a flat lerp factor.
            float b = IsGrounded ? t.brake : t.brake * airBrakeFactor;
            float decay = Mathf.Exp(-b * dt);

            if (!hasInput)
            {
                horizontal *= decay;
            }
            else
            {
                // Damp only the component perpendicular to input (player.js:217-224).
                // Kills cross-axis drift when steering without touching along-axis tuning,
                // which is most of why the prototype changes direction so cleanly.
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
            // Above maxSpeed, ease back down rather than clamping — lets a boost
            // overshoot briefly and settle instead of snapping.
            if (speed > t.maxSpeed)
            {
                float target = Mathf.Lerp(speed, t.maxSpeed, 1f - Mathf.Exp(-softCapLambda * dt));
                horizontal *= target / speed;
            }

            if (heavyPush && hasInput)
            {
                // Heavy push: ground speed along the input follows a commanded ramp (accel _pushAccel, cap _pushMaxSpeed) instead of
                // the free-run integration, and the crate is driven to the same speed (PushableCrate), so the player and the crate move as
                // one body at a walking pace. Speed above the cap (the run-up) is shed at PushOverCapDecel.
                if (_pushCmd < 0f) _pushCmd = Mathf.Max(0f, Vector2.Dot(preAccelHorizontal, dir));
                _pushCmd = _pushCmd > _pushMaxSpeed
                    ? Mathf.MoveTowards(_pushCmd, _pushMaxSpeed, PushOverCapDecel * dt)
                    : Mathf.MoveTowards(_pushCmd, _pushMaxSpeed, _pushAccel * dt);
                Vector2 perp = horizontal - Vector2.Dot(horizontal, dir) * dir;
                horizontal = dir * _pushCmd + perp;
            }
            else _pushCmd = -1f;

            bool jumping = _jumpQueued && IsGrounded && t.jumpVelocity > 0f && _jumpLockoutTimer <= 0f;
            // The suspend timer is what keeps a jump alive. For a few ticks after launch
            // the player is still inside the ground probe's tolerance, so IsGrounded is
            // still true -- and sticking to the surface there would overwrite the launch
            // velocity and cancel the jump outright.
            bool onSlope = IsGrounded && !jumping && _slopeSuspendTimer <= 0f
                && _groundNormal.y > Mathf.Cos(maxSlopeAngle * Mathf.Deg2Rad);
            _jumpQueued = false;

            if (onSlope)
            {
                // Move along the surface instead of integrating gravity into it. Adding
                // t.gravity every grounded tick leaves the contact solver to cancel it,
                // and on a tilted face that cancellation reappears as downhill drift:
                // walking *across* a ramp slid you down it, and climbing fought a pull
                // that descending got for free.
                Vector3 flat = new Vector3(horizontal.x, 0f, horizontal.y);
                Vector3 along = Vector3.ProjectOnPlane(flat, _groundNormal);
                // Re-normalise so a slope costs no speed — projection alone shortens the
                // vector, which would quietly make every ramp slower than flat ground.
                if (along.sqrMagnitude > 0.000001f) along = along.normalized * flat.magnitude;

                // Stick along the surface normal, never straight down: a downward stick
                // on a slope has a downhill component and reintroduces the same creep.
                // Deliberately gentle. The stick becomes a contact force, and friction
                // is allowed to cancel a proportional share of horizontal speed each
                // tick -- at 1.5 that share exceeded Solid's per-tick acceleration and
                // pinned the player in place.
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

        /// <summary>
        /// Omni-directional drift (player.js:194-207), with one deliberate deviation:
        /// the prototype applies a constant upward buoy every tick; here, Space held
        /// drives the same rise, but releasing it removes the lift entirely and lets
        /// t.gravity (a gentle pull, not Solid/Liquid's harsh fall) sink the player.
        /// Drag (exponential, all 3 axes) is what makes the sink read as a decay
        /// rather than an instant cutoff — residual rise velocity bleeds off first.
        /// </summary>
        private void UpdateGasMovement(StateTuning t, float dt)
        {
            _jumpQueued = false; // Gas never jumps; don't let a latched press leak into Solid later

            Vector3 v = _rb.linearVelocity;
            Vector2 dir = _moveInput.sqrMagnitude > 0f ? _moveInput.normalized : Vector2.zero;

            v.x += dir.x * t.accel * dt;
            v.z += dir.y * t.accel * dt;
            v.y += (_risePressed ? t.accel : t.gravity) * dt;

            float dragFactor = Mathf.Exp(-t.drag * dt);
            v *= dragFactor;

            bool pushed = _externalAccel != Vector3.zero;
            if (pushed) v += _externalAccel * dt;

            float speed = v.magnitude;
            float cap = pushed ? t.maxSpeed * 2.5f : t.maxSpeed;
            if (speed > cap)
            {
                v *= cap / speed;
            }

            _rb.linearVelocity = v;
        }

        private bool CheckGrounded()
        {
            // Probe from the capsule's bottom tip (center - height/2), which is
            // always local (0,0,0) since StateTuning.ColliderCenter keeps the capsule
            // feet-anchored — this works unmodified across every state's dimensions.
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

            // The overlap answers *whether* we are grounded; it cannot say what we are
            // standing on. A short cast from just above the probe supplies the normal
            // the slope handling needs, defaulting to flat if it finds nothing.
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

        private void OnDrawGizmosSelected()
        {
            var capsule = GetComponent<CapsuleCollider>();
            if (capsule == null) return;

            Vector3 origin = transform.TransformPoint(
                capsule.center - Vector3.up * (capsule.height * 0.5f));
            origin += Vector3.down * groundProbeOffset;

            Gizmos.color = Application.isPlaying && IsGrounded ? Color.green : Color.yellow;
            Gizmos.DrawWireSphere(origin, groundProbeRadius);
        }
    }
}
