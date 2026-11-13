using UnityEngine;
using Stateless.Player;

namespace Stateless.World
{
    /// <summary>
    /// Base for trigger volumes that act on the player continuously. Tracks the player with
    /// OnTriggerEnter/Stay/Exit plus a bounds.Intersects guard (the LiquidSocket pattern), so a missed
    /// exit event, or a capsule resized by a state switch while standing still, cannot leave it stuck.
    /// </summary>
    [RequireComponent(typeof(Collider))]
    public abstract class PlayerTriggerZone : MonoBehaviour
    {
        private Collider _trigger;
        private PlayerStateMachine _player;

        protected PlayerStateMachine Player => _player;

        protected virtual void Awake() { _trigger = GetComponent<Collider>(); }

        private void OnTriggerEnter(Collider other) { Track(other); }
        private void OnTriggerStay(Collider other) { Track(other); }

        private void Track(Collider other)
        {
            if (_player != null) return;
            var sm = other.GetComponentInParent<PlayerStateMachine>();
            if (sm == null) return;
            _player = sm;
            OnPlayerEntered(sm);
        }

        private void OnTriggerExit(Collider other)
        {
            var sm = other.GetComponentInParent<PlayerStateMachine>();
            if (sm != null && sm == _player) Release();
        }

        private void Release()
        {
            var sm = _player;
            _player = null;
            OnPlayerExited(sm);
        }

        private bool StillTouching(PlayerStateMachine sm)
        {
            var col = sm.GetComponent<Collider>();
            return col != null && _trigger.bounds.Intersects(col.bounds);
        }

        protected virtual void FixedUpdate()
        {
            if (_player == null) return;
            if (!StillTouching(_player)) { Release(); return; }
            TickPlayer(_player, Time.fixedDeltaTime);
        }

        protected virtual void OnDisable() { _player = null; }

        protected virtual void OnPlayerEntered(PlayerStateMachine player) { }
        protected virtual void OnPlayerExited(PlayerStateMachine player) { }
        protected abstract void TickPlayer(PlayerStateMachine player, float dt);
    }
}
