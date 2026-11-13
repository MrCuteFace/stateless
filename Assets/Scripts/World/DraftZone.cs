using System;
using UnityEngine;
using Stateless.Player;

namespace Stateless.World
{
    /// <summary>Fan draft: pushes a Gas player along the zone's local direction (PLAN 4.5).</summary>
    public class DraftZone : PlayerTriggerZone, ISignalConsumer
    {
        [SerializeField] private Vector3 localDirection = new Vector3(0f, -1f, 0f);
        [SerializeField] private float gasAcceleration = 46f;
        [SerializeField] private bool startRunning = true;
        [SerializeField] private bool invertPower;

        public bool IsRunning { get; private set; }
        public event Action<bool> RunningChanged;

        protected override void Awake()
        {
            base.Awake();
            IsRunning = startRunning;
        }

        public void SetPowered(bool powered)
        {
            bool running = invertPower ? !powered : powered;
            if (running == IsRunning) return;
            IsRunning = running;
            RunningChanged?.Invoke(running);
        }

        protected override void TickPlayer(PlayerStateMachine player, float dt)
        {
            if (!IsRunning || player.CurrentState != MatterState.Gas) return;
            var motor = player.GetComponent<PlayerMotor>();
            if (motor == null) return;
            motor.AddExternalAcceleration(transform.TransformDirection(localDirection).normalized * gasAcceleration);
        }
    }
}
