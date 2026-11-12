using UnityEngine;

namespace Stateless.World
{
    /// <summary>
    /// Trigger volume PlayerCarry checks on Q — accepting a held Carryable seats it in
    /// place and powers the linked SlidingDoor (main.js tryApply, main.js:251-265).
    /// Requires a trigger Collider on this GameObject so PlayerCarry can detect
    /// standing inside it.
    /// </summary>
    public class DoorSocket : SignalSource
    {
        [SerializeField] private SlidingDoor door;
        [Tooltip("Local point (relative to this socket) the accepted object snaps to.")]
        [SerializeField] private Vector3 seatOffset = Vector3.zero;

        public bool IsFilled { get; private set; }

        public event System.Action Inserted;

        /// <summary>Called by PlayerCarry when Q is pressed while holding something inside this trigger.</summary>
        public void Insert(Carryable carryable)
        {
            if (IsFilled) return;
            IsFilled = true;

            carryable.transform.SetParent(transform, worldPositionStays: false);
            carryable.transform.localPosition = seatOffset;
            carryable.transform.localRotation = Quaternion.identity;
            carryable.Rb.isKinematic = true;
            if (carryable.Col != null) carryable.Col.enabled = false;

            SetActive(true);
            if (door != null) door.Open();
            Inserted?.Invoke();
        }
    }
}
