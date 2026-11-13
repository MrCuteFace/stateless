using UnityEngine;
using UnityEngine.InputSystem;

namespace Stateless.Player
{
    /// <summary>
    /// Owns the current matter state: which tuning profile PlayerMotor reads, the
    /// CapsuleCollider's size, Rigidbody mass, and which visual root is active.
    ///
    /// Switching is refused if the target form wouldn't fit — Physics.OverlapCapsule
    /// against the target dimensions, anchored at the current feet position and
    /// checked only upward, exactly like player.js's trySwitch/fitsAt (player.js:127-141).
    /// Anchoring at the feet (rather than a fixed center) means switching to a taller
    /// form while grounded checks the open space above you, not the floor below you.
    /// </summary>
    [RequireComponent(typeof(Rigidbody))]
    [RequireComponent(typeof(CapsuleCollider))]
    public class PlayerStateMachine : MonoBehaviour
    {
        [Header("Per-state tuning (player.js TUNE/DIMS)")]
        [SerializeField]
        private StateTuning solid = new StateTuning
        {
            gravity = -25f, accel = 42f, airAccel = 16f, maxSpeed = 6f, brake = 12f, jumpVelocity = 8f,
            mass = 80f, colliderRadius = 0.35f, colliderHeight = 1.7f,
        };

        [SerializeField]
        private StateTuning liquid = new StateTuning
        {
            gravity = -50f, accel = 58f, airAccel = 30f, maxSpeed = 9f, brake = 3.5f, jumpVelocity = 0f,
            mass = 1f, colliderRadius = 0.55f, colliderHeight = 1.1f,
        };

        [SerializeField]
        private StateTuning gas = new StateTuning
        {
            // gravity here is the gentle sink pull while Space is released; accel is
            // reused for both horizontal drift and vertical rise while Space is held
            // (player.js does the same dual-use with TUNE.G.accel). drag/maxSpeed match
            // the prototype's TUNE.G exactly.
            gravity = -3f, accel = 9.5f, airAccel = 9.5f, maxSpeed = 4.6f, brake = 3f, jumpVelocity = 0f, drag = 1.15f,
            mass = 1f, colliderRadius = 0.4f, colliderHeight = 0.8f,
        };

        [Header("Visual roots (toggled on switch)")]
        [SerializeField] private GameObject visualSolid;
        [SerializeField] private GameObject visualLiquid;
        [SerializeField] private GameObject visualGas;

        [Header("Fit check")]
        [Tooltip("Extra clearance so a switch isn't refused by contact-level float noise.")]
        [SerializeField] private float fitCheckSkin = 0.02f;

        private Rigidbody _rb;
        private CapsuleCollider _capsule;
        private readonly Collider[] _fitHits = new Collider[8];

        public MatterState CurrentState { get; private set; } = MatterState.Solid;
        public StateTuning CurrentTuning => TuningFor(CurrentState);

        /// <summary>Fired after a switch completes. Used by PlayerCarry to force-drop held objects on entering Gas (GDD 2.4, player.js:173-177).</summary>
        public event System.Action<MatterState, MatterState> StateChanged;

        /// <summary>Fired when a TrySwitch is refused for lack of room.</summary>
        public event System.Action<MatterState> SwitchRefused;

        /// <summary>Fired on every completed switch: previous, next, forced (hazard).</summary>
        public event System.Action<MatterState, MatterState, bool> StateChangedDetailed;

        /// <summary>False: keyboard 1/2/3 are ignored. TrySwitch/ForceSwitch still work.</summary>
        public bool InputEnabled { get; set; } = true;

        /// <summary>
        /// True when a PlayerMorph owns the visual roots (CHARACTER_PLAN 5.1): ApplySwitch then leaves Visual_* activation alone.
        /// A player without PlayerMorph (JunctionRoom, test rooms) keeps the instant toggle.
        /// </summary>
        public bool ExternalVisualControl { get; set; }

        private void Awake()
        {
            _rb = GetComponent<Rigidbody>();
            _capsule = GetComponent<CapsuleCollider>();
            ApplyStateImmediate(CurrentState);
        }

        private void Update()
        {
            if (!InputEnabled) return;
            var kb = Keyboard.current;
            if (kb == null) return;

            if (kb.digit1Key.wasPressedThisFrame || kb.numpad1Key.wasPressedThisFrame) RequestSwitch(MatterState.Solid);
            else if (kb.digit2Key.wasPressedThisFrame || kb.numpad2Key.wasPressedThisFrame) RequestSwitch(MatterState.Liquid);
            else if (kb.digit3Key.wasPressedThisFrame || kb.numpad3Key.wasPressedThisFrame) RequestSwitch(MatterState.Gas);
        }

        /// <summary>How long a keyboard switch that does not fit yet keeps retrying before SwitchRefused fires (CHARACTER_PLAN 4.2 / C04).</summary>
        public const float SwitchBufferSeconds = 0.25f;

        private bool _hasPending;
        private MatterState _pending;
        private float _pendingDeadline;

        /// <summary>
        /// Buffered switch for real players: switches at once if the target fits, otherwise remembers it and retries every
        /// FixedUpdate for <see cref="SwitchBufferSeconds"/>. SwitchRefused fires only if the window expires. A newer request
        /// replaces the pending one. TrySwitch / ForceSwitch stay immediate.
        /// </summary>
        public void RequestSwitch(MatterState target)
        {
            _hasPending = false;
            if (target == CurrentState) return;
            if (FitsAt(target)) { ApplySwitch(target, false); return; }
            _hasPending = true;
            _pending = target;
            _pendingDeadline = Time.time + SwitchBufferSeconds;
        }

        private void FixedUpdate()
        {
            if (!_hasPending) return;
            if (_pending == CurrentState) { _hasPending = false; return; }
            if (FitsAt(_pending)) { _hasPending = false; ApplySwitch(_pending, false); }
            else if (Time.time >= _pendingDeadline)
            {
                _hasPending = false;
                Debug.Log($"[PlayerStateMachine] Not enough room to shift to {_pending}.");
                SwitchRefused?.Invoke(_pending);
            }
        }

        private StateTuning TuningFor(MatterState state) => state switch
        {
            MatterState.Solid => solid,
            MatterState.Liquid => liquid,
            MatterState.Gas => gas,
            _ => solid,
        };

        public void TrySwitch(MatterState target)
        {
            _hasPending = false;
            if (target == CurrentState) return;
            if (!FitsAt(target))
            {
                Debug.Log($"[PlayerStateMachine] Not enough room to shift to {target}.");
                SwitchRefused?.Invoke(target);
                return;
            }
            ApplySwitch(target, false);
        }

        /// <summary>
        /// Hazard-driven transition that skips the fit check. The live wire does not
        /// negotiate: contact converts Liquid to Gas whether or not the target form would
        /// have been allowed to fit there (GDD Section 3, "Exposed Circuits / Live Wires").
        /// In practice Gas is smaller than Liquid on every axis so the check would pass
        /// anyway, but a hazard whose effect depends on surrounding geometry would be a
        /// puzzle bug waiting to happen.
        /// </summary>
        public void ForceSwitch(MatterState target)
        {
            _hasPending = false;
            if (target == CurrentState) return;
            ApplySwitch(target, true);
        }

        private bool FitsAt(MatterState target)
        {
            var t = TuningFor(target);
            float r = Mathf.Max(0.01f, t.colliderRadius - fitCheckSkin);
            Vector3 bottom = transform.position + Vector3.up * t.colliderRadius;
            Vector3 top = transform.position + Vector3.up * (t.colliderHeight - t.colliderRadius);

            int count = Physics.OverlapCapsuleNonAlloc(
                bottom, top, r, _fitHits, ~0, QueryTriggerInteraction.Ignore);

            for (int i = 0; i < count; i++)
            {
                if (_fitHits[i].transform.root != transform.root) return false;
            }
            return true;
        }

        private void ApplySwitch(MatterState target, bool forced)
        {
            var t = TuningFor(target);
            var prev = CurrentState;
            CurrentState = target;

            _capsule.radius = t.colliderRadius;
            _capsule.height = t.colliderHeight;
            _capsule.center = t.ColliderCenter;
            _rb.mass = t.mass;

            // Momentum carries across the switch, clamped to the new form's cap
            // (player.js applySwitch, player.js:154-179). Gas additionally clamps
            // vertical speed — no coherent surface to carry a hard fall into.
            var v = _rb.linearVelocity;
            v.x = Mathf.Clamp(v.x, -t.maxSpeed, t.maxSpeed);
            v.z = Mathf.Clamp(v.z, -t.maxSpeed, t.maxSpeed);
            if (target == MatterState.Gas) v.y = Mathf.Clamp(v.y, -2.5f, 2.5f);
            _rb.linearVelocity = v;

            if (!ExternalVisualControl)
            {
                SetVisual(prev, active: false);
                SetVisual(target, active: true);
            }

            StateChanged?.Invoke(prev, target);
            StateChangedDetailed?.Invoke(prev, target, forced);
        }

        private void ApplyStateImmediate(MatterState state)
        {
            var t = TuningFor(state);
            _capsule.radius = t.colliderRadius;
            _capsule.height = t.colliderHeight;
            _capsule.center = t.ColliderCenter;
            _rb.mass = t.mass;
            SetVisual(MatterState.Solid, state == MatterState.Solid);
            SetVisual(MatterState.Liquid, state == MatterState.Liquid);
            SetVisual(MatterState.Gas, state == MatterState.Gas);
        }

        private void SetVisual(MatterState state, bool active)
        {
            var go = state switch
            {
                MatterState.Solid => visualSolid,
                MatterState.Liquid => visualLiquid,
                MatterState.Gas => visualGas,
                _ => null,
            };
            if (go != null) go.SetActive(active);
        }
    }
}
