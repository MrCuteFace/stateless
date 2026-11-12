using UnityEngine;
using UnityEngine.InputSystem;
using Stateless.Player;

namespace Stateless.PlayerTest
{
    /// <summary>
    /// Isolated copy of Stateless.Player.PlayerStateMachine for retuning to the
    /// generated rigs' actual proportions, without touching the shared script
    /// JunctionRoom depends on.
    ///
    /// Tuned for the Robot, whose height was MEASURED (not assumed) by baking the
    /// animated SkinnedMeshRenderer and reading its true vertex extents: 1.211m,
    /// torso ~0.43 wide, with its lowest geometry 0.125 below its own origin.
    /// Every distance/speed field (accel, airAccel, maxSpeed, jumpVelocity,
    /// colliderRadius, colliderHeight) is scaled by 1.211/1.7 ≈ 0.712 — the Robot's
    /// height ratio to the adult rig these numbers were originally tuned for.
    /// Left unscaled: gravity (a world constant, not a per-character one) and brake
    /// (a decay rate, not a distance).
    ///
    /// Note: Meshy's height_meters rigging parameter does NOT determine final import
    /// scale — the Robot was rigged at 1.0 and came out 1.21m; the Kid was rigged at
    /// 1.2 and came out ~1.0m. Always measure the imported rig.
    /// </summary>
    [RequireComponent(typeof(Rigidbody))]
    [RequireComponent(typeof(CapsuleCollider))]
    public class PlayerStateMachineTest : MonoBehaviour
    {
        [Header("Per-state tuning — scaled 0.712x from PlayerStateMachine for the measured 1.211m Robot rig")]
        [SerializeField]
        private StateTuning solid = new StateTuning
        {
            gravity = -25f, accel = 29.9f, airAccel = 11.4f, maxSpeed = 4.27f, brake = 12f, jumpVelocity = 5.7f,
            mass = 80f, colliderRadius = 0.22f, colliderHeight = 1.21f,
        };

        [SerializeField]
        private StateTuning liquid = new StateTuning
        {
            gravity = -50f, accel = 41.3f, airAccel = 21.4f, maxSpeed = 6.41f, brake = 3.5f, jumpVelocity = 0f,
            mass = 1f, colliderRadius = 0.39f, colliderHeight = 0.78f,
        };

        [SerializeField]
        private StateTuning gas = new StateTuning
        {
            gravity = -3f, accel = 6.76f, airAccel = 6.76f, maxSpeed = 3.28f, brake = 3f, jumpVelocity = 0f, drag = 1.15f,
            mass = 1f, colliderRadius = 0.28f, colliderHeight = 0.57f,
        };

        [Header("Visual roots (toggled on switch)")]
        [SerializeField] private GameObject visualSolid;
        [SerializeField] private GameObject visualLiquid;
        [SerializeField] private GameObject visualGas;

        [Header("Fit check")]
        [SerializeField] private float fitCheckSkin = 0.02f;

        private Rigidbody _rb;
        private CapsuleCollider _capsule;
        private readonly Collider[] _fitHits = new Collider[8];

        public MatterState CurrentState { get; private set; } = MatterState.Solid;
        public StateTuning CurrentTuning => TuningFor(CurrentState);

        public event System.Action<MatterState, MatterState> StateChanged;

        private void Awake()
        {
            _rb = GetComponent<Rigidbody>();
            _capsule = GetComponent<CapsuleCollider>();
            ApplyStateImmediate(CurrentState);
        }

        private void Update()
        {
            var kb = Keyboard.current;
            if (kb == null) return;

            if (kb.digit1Key.wasPressedThisFrame || kb.numpad1Key.wasPressedThisFrame) TrySwitch(MatterState.Solid);
            else if (kb.digit2Key.wasPressedThisFrame || kb.numpad2Key.wasPressedThisFrame) TrySwitch(MatterState.Liquid);
            else if (kb.digit3Key.wasPressedThisFrame || kb.numpad3Key.wasPressedThisFrame) TrySwitch(MatterState.Gas);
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
            if (target == CurrentState) return;
            if (!FitsAt(target))
            {
                Debug.Log($"[PlayerStateMachineTest] Not enough room to shift to {target}.");
                return;
            }
            ApplySwitch(target);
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

        private void ApplySwitch(MatterState target)
        {
            var t = TuningFor(target);
            var prev = CurrentState;
            CurrentState = target;

            _capsule.radius = t.colliderRadius;
            _capsule.height = t.colliderHeight;
            _capsule.center = t.ColliderCenter;
            _rb.mass = t.mass;

            var v = _rb.linearVelocity;
            v.x = Mathf.Clamp(v.x, -t.maxSpeed, t.maxSpeed);
            v.z = Mathf.Clamp(v.z, -t.maxSpeed, t.maxSpeed);
            if (target == MatterState.Gas) v.y = Mathf.Clamp(v.y, -2.5f, 2.5f);
            _rb.linearVelocity = v;

            SetVisual(prev, active: false);
            SetVisual(target, active: true);

            StateChanged?.Invoke(prev, target);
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
