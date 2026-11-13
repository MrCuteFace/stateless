using System;
using System.Collections;
using UnityEngine;

namespace Stateless.Player
{
    /// <summary>
    /// Death/respawn sequencing (PLAN 4.8). Disables input, fires Died, waits 0.8 s, then respawns via
    /// ChamberManager.Instance.RespawnPlayer() (fallback: position recorded on Awake, for scenes without a manager).
    /// </summary>
    [RequireComponent(typeof(PlayerStateMachine))]
    public class PlayerRespawn : MonoBehaviour
    {
        [SerializeField] private float respawnDelay = 0.8f;

        private PlayerMotor _motor;
        private PlayerStateMachine _machine;
        private PlayerCarry _carry;
        private Vector3 _spawn;

        public bool IsDying { get; private set; }
        public event Action<string> Died;
        public event Action Respawned;

        private void Awake()
        {
            _motor = GetComponent<PlayerMotor>();
            _machine = GetComponent<PlayerStateMachine>();
            _carry = GetComponent<PlayerCarry>();
            _spawn = transform.position;
        }

        public void Kill(string message)
        {
            if (IsDying) return;
            IsDying = true;
            SetInput(false);
            Died?.Invoke(message);
            StartCoroutine(RespawnRoutine());
        }

        /// <summary>
        /// C17: the R chamber reset puts the player back at the spawn without a death: raise Respawned so the visuals play Reform there.
        /// Ignored while dying (the respawn routine raises Respawned itself). No gameplay timing involved.
        /// </summary>
        public void NotifyReset()
        {
            if (IsDying) return;
            Respawned?.Invoke();
        }

        private IEnumerator RespawnRoutine()
        {
            yield return new WaitForSeconds(respawnDelay);
            if (Stateless.World.ChamberManager.Instance != null)
                Stateless.World.ChamberManager.Instance.RespawnPlayer();
            else
            {
                if (_carry != null && _carry.IsHolding) _carry.Drop();
                _machine.ForceSwitch(MatterState.Solid);
                _motor.Teleport(_spawn);
            }
            SetInput(true);
            IsDying = false;
            Respawned?.Invoke();
        }

        private void SetInput(bool on)
        {
            if (_motor != null) _motor.InputEnabled = on;
            if (_machine != null) _machine.InputEnabled = on;
            if (_carry != null) _carry.InputEnabled = on;
        }
    }
}
