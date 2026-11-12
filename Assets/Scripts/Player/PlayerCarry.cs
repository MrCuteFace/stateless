using UnityEngine;
using UnityEngine.InputSystem;
using Stateless.World;

namespace Stateless.Player
{
    /// <summary>
    /// E/Q held-object system, adapted from main.js's tryPickup/tryApply
    /// (main.js:237-265). E toggles: picks up the nearest Carryable in range while
    /// empty-handed (Solid-only, matching the fuse cell's grip requirement), or drops
    /// whatever's held on the spot if already holding something. Q seats the held
    /// object if standing inside a DoorSocket's trigger. Switching to Gas also
    /// force-drops (a deviation from the prototype, which only ever drops via
    /// socketing or a forced Gas switch — here E gives the player an explicit way to
    /// let go too).
    ///
    /// Rather than reparenting into a per-state hold socket (which would need the
    /// object to hop between Visual_Solid/Visual_Liquid as they activate/deactivate),
    /// the held object's transform is driven directly here every LateUpdate — Solid
    /// carries it chest-high in front of the model (following Visual_Solid's facing),
    /// Liquid floats it flat overhead (main.js updateFuse, main.js:148-161). Gas
    /// force-drops on entry (GDD 2.4, player.js:173-177) since it "has no coherent
    /// surface to hold matter".
    /// </summary>
    [RequireComponent(typeof(PlayerStateMachine))]
    public class PlayerCarry : MonoBehaviour
    {
        [Tooltip("OverlapSphere radius used to find a Carryable in range on E.")]
        [SerializeField] private float pickupRange = 1.8f;

        [Header("Solid hold pose (relative to Visual_Solid)")]
        [SerializeField] private float solidForwardOffset = 0.45f;
        [SerializeField] private float solidHeightOffset = 1.0f;

        [Header("Liquid hold pose (relative to Player root)")]
        [SerializeField] private float liquidHeightOffset = 0.3f;

        private PlayerStateMachine _stateMachine;
        private Transform _visualSolid;
        private Carryable _held;
        private DoorSocket _currentSocket;
        private readonly Collider[] _pickupHits = new Collider[8];

        public bool IsHolding => _held != null;

        private void Awake()
        {
            _stateMachine = GetComponent<PlayerStateMachine>();
            _visualSolid = transform.Find("Visual_Solid");
        }

        private void OnEnable()
        {
            _stateMachine.StateChanged += HandleStateChanged;
        }

        private void OnDisable()
        {
            _stateMachine.StateChanged -= HandleStateChanged;
        }

        private void Update()
        {
            var kb = Keyboard.current;
            if (kb == null) return;

            if (kb.eKey.wasPressedThisFrame)
            {
                if (_held != null) Drop();
                else TryPickup();
            }
            if (kb.qKey.wasPressedThisFrame) TryApply();
        }

        private void LateUpdate()
        {
            if (_held == null) return;

            Transform t = _held.transform;
            if (_stateMachine.CurrentState == MatterState.Solid && _visualSolid != null)
            {
                t.SetPositionAndRotation(
                    _visualSolid.position + _visualSolid.forward * solidForwardOffset + Vector3.up * solidHeightOffset,
                    _visualSolid.rotation);
            }
            else
            {
                t.SetPositionAndRotation(
                    transform.position + Vector3.up * liquidHeightOffset,
                    Quaternion.identity);
            }
        }

        private void TryPickup()
        {
            if (_held != null) return;
            if (_stateMachine.CurrentState != MatterState.Solid) return;

            int count = Physics.OverlapSphereNonAlloc(transform.position, pickupRange, _pickupHits);
            float bestSqrDist = float.MaxValue;
            Carryable target = null;
            for (int i = 0; i < count; i++)
            {
                var candidate = _pickupHits[i].GetComponent<Carryable>();
                if (candidate == null) continue;

                float sqrDist = (candidate.transform.position - transform.position).sqrMagnitude;
                if (sqrDist < bestSqrDist)
                {
                    bestSqrDist = sqrDist;
                    target = candidate;
                }
            }
            if (target == null) return;

            _held = target;
            _held.Rb.isKinematic = true;
            if (_held.Col != null) _held.Col.enabled = false;
        }

        private void TryApply()
        {
            if (_held == null || _currentSocket == null) return;

            _currentSocket.Insert(_held);
            _held = null;
        }

        private void HandleStateChanged(MatterState prev, MatterState target)
        {
            if (target == MatterState.Gas) Drop();
        }

        private void Drop()
        {
            if (_held == null) return;

            _held.Rb.isKinematic = false;
            if (_held.Col != null) _held.Col.enabled = true;
            _held = null;
        }

        private void OnTriggerEnter(Collider other)
        {
            var socket = other.GetComponent<DoorSocket>();
            if (socket != null) _currentSocket = socket;
        }

        private void OnTriggerExit(Collider other)
        {
            var socket = other.GetComponent<DoorSocket>();
            if (socket != null && socket == _currentSocket) _currentSocket = null;
        }
    }
}
