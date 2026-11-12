using System;
using UnityEngine;

namespace Stateless.World
{
    /// <summary>
    /// Common contract for anything in the room that can power something else — the
    /// pressure plate, the fuse socket, the release lever. Consumers (SignalGate) only
    /// ever see IsActive and Changed, so adding a new kind of trigger never means
    /// touching the things it drives.
    ///
    /// Latching exists because two of the Junction Room's three signals have to survive
    /// the player leaving: the fuse socket is filled as Liquid but the live wire
    /// immediately forces the player into Gas, and the release lever is pulled once from
    /// a ledge the player then floats off. A non-latching source (the pressure plate)
    /// tracks its condition live instead, which is what makes the crate necessary —
    /// standing on the plate as Solid works, but you can't then leave Solid.
    /// </summary>
    public abstract class SignalSource : MonoBehaviour
    {
        [Header("Signal")]
        [Tooltip("Once active, stays active even if the activating condition goes away.")]
        [SerializeField] private bool latching;
        [Tooltip("Log every state change. Cheap, and worth keeping on while the room is being tuned.")]
        [SerializeField] private bool logChanges = true;

        public bool IsActive { get; private set; }

        /// <summary>Fired only on an actual change, never on a repeated re-assert.</summary>
        public event Action<SignalSource, bool> Changed;

        protected void SetActive(bool value)
        {
            // A latched source ignores everything after the first activation.
            if (latching && IsActive) return;
            if (value == IsActive) return;

            IsActive = value;
            if (logChanges) Debug.Log($"[Signal] {name} -> {(value ? "ON" : "OFF")}", this);
            Changed?.Invoke(this, value);
        }
    }
}
