using UnityEngine;
using Stateless.Player;

namespace Stateless.World
{
    /// <summary>
    /// The fuse socket: a channel only Liquid can fill, completing the circuit (GDD
    /// Section 3, "Exposed Circuits / Live Wires" — Liquid's conductivity verb).
    ///
    /// Set latching on this one. The room depends on it: the live wire sitting beside the
    /// socket forces the player out of Liquid the moment the circuit closes, so a socket
    /// that only stayed powered while occupied would switch itself off during the very
    /// transition it is supposed to cause, and the room would be unsolvable.
    ///
    /// Occupancy is re-checked every FixedUpdate for the same reason PressurePlate does
    /// it: entering as Gas and then pressing 2 fires no trigger event, but should still
    /// fill the socket.
    /// </summary>
    [RequireComponent(typeof(Collider))]
    public class LiquidSocket : SignalSource
    {
        [Header("Fill visual")]
        [Tooltip("Renderer tinted while the socket is filled. Optional.")]
        [SerializeField] private Renderer fillRenderer;
        [SerializeField] private Color emptyColor = new Color(0.18f, 0.22f, 0.28f);
        [SerializeField] private Color filledColor = new Color(0.25f, 0.65f, 0.95f);

        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

        private PlayerStateMachine _player;
        private Collider _trigger;
        private MaterialPropertyBlock _block;
        private bool _shown;

        private void Awake()
        {
            _trigger = GetComponent<Collider>();
            _block = new MaterialPropertyBlock();
            Paint(false);
        }

        /// <summary>Same guard as LiveWire: a missed exit event must not leave the socket believing it is still occupied.</summary>
        private bool StillTouching(PlayerStateMachine sm)
        {
            var col = sm.GetComponent<Collider>();
            return col != null && _trigger.bounds.Intersects(col.bounds);
        }

        private void OnTriggerEnter(Collider other)
        {
            var sm = other.GetComponentInParent<PlayerStateMachine>();
            if (sm != null) _player = sm;
        }

        private void OnTriggerExit(Collider other)
        {
            var sm = other.GetComponentInParent<PlayerStateMachine>();
            if (sm != null && sm == _player) _player = null;
        }

        private void FixedUpdate()
        {
            if (_player != null && !StillTouching(_player)) _player = null;
            SetActive(_player != null && _player.CurrentState == MatterState.Liquid);
            if (IsActive != _shown) Paint(IsActive);
        }

        private void Paint(bool filled)
        {
            _shown = filled;
            if (fillRenderer == null) return;

            fillRenderer.GetPropertyBlock(_block);
            _block.SetColor(BaseColorId, filled ? filledColor : emptyColor);
            fillRenderer.SetPropertyBlock(_block);
        }
    }
}
