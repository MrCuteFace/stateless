using UnityEngine;

namespace Stateless.World
{
    /// <summary>
    /// Marks an object as pickup-able by PlayerCarry (main.js's fuse cell, generalized).
    /// Purely a marker plus cached components — PlayerCarry and DoorSocket own all the
    /// behavior around when it's held, dropped, or seated.
    /// </summary>
    [RequireComponent(typeof(Rigidbody))]
    public class Carryable : MonoBehaviour
    {
        public Rigidbody Rb { get; private set; }
        public Collider Col { get; private set; }

        private void Awake()
        {
            Rb = GetComponent<Rigidbody>();
            Col = GetComponent<Collider>();
        }
    }
}
