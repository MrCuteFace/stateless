using System;
using UnityEngine;
using Stateless.Player;

namespace Stateless.World
{
    /// <summary>Heater, cooling grate, live wire, drain: converts and/or kills the player by state (PLAN 4.4).</summary>
    public class HazardZone : PlayerTriggerZone, ISignalConsumer
    {
        [Header("Convert")]
        [SerializeField] private bool convert;
        [SerializeField] private MatterState convertFrom = MatterState.Liquid;
        [SerializeField] private MatterState convertTo = MatterState.Gas;

        [Header("Kill")]
        [SerializeField] private bool killSolid;
        [SerializeField] private bool killLiquid;
        [SerializeField] private bool killGas;
        [SerializeField] private string deathMessage = "";

        [Header("Power")]
        [SerializeField] private bool startActive = true;
        [Tooltip("If true, SetPowered(true) turns the zone off.")]
        [SerializeField] private bool invertPower;

        private bool _killedThisEntry;

        public bool IsActive { get; private set; }
        public event Action<bool> ActiveChanged;
        public event Action<MatterState, MatterState> Converted;
        public event Action Killed;

        protected override void Awake()
        {
            base.Awake();
            IsActive = startActive;
        }

        public void SetPowered(bool powered)
        {
            bool active = invertPower ? !powered : powered;
            if (active == IsActive) return;
            IsActive = active;
            ActiveChanged?.Invoke(active);
        }

        protected override void OnPlayerEntered(PlayerStateMachine player) { _killedThisEntry = false; }

        protected override void TickPlayer(PlayerStateMachine player, float dt)
        {
            if (!IsActive) return;
            var state = player.CurrentState;

            bool kills = (state == MatterState.Solid && killSolid)
                      || (state == MatterState.Liquid && killLiquid)
                      || (state == MatterState.Gas && killGas);
            if (kills)
            {
                var respawn = player.GetComponent<PlayerRespawn>();
                if (respawn != null)
                {
                    if (respawn.IsDying) return;
                    respawn.Kill(deathMessage);
                }
                else
                {
                    if (_killedThisEntry) return;
                    _killedThisEntry = true;
                }
                Killed?.Invoke();
                return;
            }

            if (convert && state == convertFrom)
            {
                player.ForceSwitch(convertTo);
                Converted?.Invoke(convertFrom, convertTo);
            }
        }
    }
}
