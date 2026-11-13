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
        [Header("Pickup / follow (CHARACTER_PLAN 4.2, 4.3)")]
        [Tooltip("The object stays where it was picked up for this long (the hand is still reaching down).")]
        [SerializeField] private float pickupHoldTime = 0.22f;
        [Tooltip("Time since pickup at which the object has reached the hold pose.")]
        [SerializeField] private float pickupSettleTime = 0.50f;
        [Tooltip("Exponential follow rate of the held object toward the hold pose (higher = tighter).")]
        [SerializeField] private float followRate = 18f;

        private Vector3 _pickupPos, _visPos;
        private Quaternion _pickupRot, _visRot;
        private float _pickupTime;
        private readonly Collider[] _pickupHits = new Collider[32];

        public bool IsHolding => _held != null;
        public Carryable Held => _held;
        public bool InputEnabled { get; set; } = true;

        /// <summary>Seconds since the current object was picked up; 0 while not holding.</summary>
        public float TimeSincePickup => _held != null ? Time.time - _pickupTime : 0f;

        public event System.Action<Carryable> PickedUp;
        public event System.Action<Carryable> Dropped;
        public event System.Action<Carryable, DoorSocket> Applied;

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
            if (!InputEnabled) return;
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
            Vector3 holdPos; Quaternion holdRot;
            if (_stateMachine.CurrentState == MatterState.Solid && _visualSolid != null)
            {
                holdPos = _visualSolid.position + _visualSolid.forward * solidForwardOffset + Vector3.up * solidHeightOffset;
                holdRot = _visualSolid.rotation;
            }
            else
            {
                holdPos = transform.position + Vector3.up * liquidHeightOffset;
                holdRot = Quaternion.identity;
            }

            float since = Time.time - _pickupTime;
            if (since < pickupHoldTime)
            {
                _visPos = _pickupPos; _visRot = _pickupRot;
            }
            else if (since < pickupSettleTime)
            {
                float u = Mathf.Clamp01((since - pickupHoldTime) / Mathf.Max(0.01f, pickupSettleTime - pickupHoldTime));
                u = u * u * (3f - 2f * u);
                _visPos = Vector3.Lerp(_pickupPos, holdPos, u);
                _visRot = Quaternion.Slerp(_pickupRot, holdRot, u);
            }
            else
            {
                float k = 1f - Mathf.Exp(-followRate * Time.deltaTime);
                _visPos = Vector3.Lerp(_visPos, holdPos, k);
                _visRot = Quaternion.Slerp(_visRot, holdRot, k);
            }
            t.SetPositionAndRotation(_visPos, _visRot);
        }

        public bool TryPickup()
        {
            if (_held != null) return false;
            if (_stateMachine.CurrentState != MatterState.Solid) return false;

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
            if (target == null) return false;

            _held = target;
            _pickupPos = _visPos = _held.transform.position;
            _pickupRot = _visRot = _held.transform.rotation;
            _pickupTime = Time.time;
            _held.Rb.isKinematic = true;
            if (_held.Col != null) _held.Col.enabled = false;
            PickedUp?.Invoke(_held);
            return true;
        }

        public bool TryApply()
        {
            if (_held == null || _currentSocket == null) return false;

            var item = _held;
            var socket = _currentSocket;
            socket.Insert(item);
            if (!socket.IsFilled) return false;
            _held = null;
            Applied?.Invoke(item, socket);
            return true;
        }

        private void HandleStateChanged(MatterState prev, MatterState target)
        {
            if (target == MatterState.Gas) Drop();
        }

        public bool Drop()
        {
            if (_held == null) return false;

            var item = _held;
            _held.Rb.isKinematic = false;
            if (_held.Col != null) _held.Col.enabled = true;
            _held = null;
            Dropped?.Invoke(item);
            return true;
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
