using System;
using System.Collections;
using NUnit.Framework;
using Stateless.Player;
using UnityEngine;

namespace Stateless.Tests
{
    /// <summary>
    /// Drives the real PlayerMotor through SetInputOverride. Never sets positions
    /// (set-up Teleports are done by the test, not the bot).
    /// </summary>
    public sealed class PlayerBot
    {
        private readonly GameObject _player;
        private readonly PlayerMotor _motor;
        private readonly PlayerStateMachine _sm;

        public bool LastStepTimedOut { get; private set; }

        public PlayerBot(GameObject player)
        {
            _player = player;
            _motor = player.GetComponent<PlayerMotor>();
            _sm = player.GetComponent<PlayerStateMachine>();
            Assert.IsNotNull(_motor, "PlayerBot: player has no PlayerMotor");
            Assert.IsNotNull(_sm, "PlayerBot: player has no PlayerStateMachine");
        }

        private float HorizontalSpeed
        {
            get { var v = _motor.Velocity; return new Vector2(v.x, v.z).magnitude; }
        }

        private float BrakeRate()
        {
            switch (_sm.CurrentState)
            {
                case MatterState.Solid: return 12f;
                case MatterState.Liquid: return 3.5f;
                default: return 1.15f; // Gas drag
            }
        }

        private void Fail(string what, bool expectTimeout)
        {
            LastStepTimedOut = true;
            _motor.ClearInputOverride();
            if (!expectTimeout)
                Assert.Fail($"PlayerBot step '{what}' timed out; last position {_player.transform.position}");
        }

        public IEnumerator MoveTo(Vector3 world, float tolerance = 0.45f, float timeout = 8f, bool expectTimeout = false)
        {
            return Steer(world, tolerance, timeout, expectTimeout, false, $"MoveTo {world}");
        }

        public IEnumerator FlyTo(Vector3 world, float tolerance = 0.5f, float timeout = 10f, bool expectTimeout = false)
        {
            return Steer(world, tolerance, timeout, expectTimeout, true, $"FlyTo {world}");
        }

        private IEnumerator Steer(Vector3 target, float tol, float timeout, bool expectTimeout, bool fly, string name)
        {
            LastStepTimedOut = false;
            float end = Time.time + timeout;
            while (Time.time < end)
            {
                Vector3 pos = _player.transform.position;
                Vector2 delta = new Vector2(target.x - pos.x, target.z - pos.z);
                float dist = delta.magnitude;
                float speed = HorizontalSpeed;
                bool yOk = !fly || Mathf.Abs(pos.y - target.y) <= tol;
                if (dist <= tol && yOk && speed < 1.5f)
                {
                    _motor.ClearInputOverride();
                    yield break;
                }

                bool release = dist <= speed / BrakeRate() + tol * 0.5f;
                bool rise = fly && pos.y < target.y - 0.1f;
                Vector2 dir = release ? Vector2.zero : delta / Mathf.Max(dist, 0.0001f);
                // Stopped short of the target: push again.
                if (release && speed < 0.5f && dist > tol) dir = delta / dist;
                _motor.SetInputOverride(dir, rise);
                yield return new WaitForFixedUpdate();
            }
            Fail(name, expectTimeout);
        }

        public IEnumerator Hold(Vector2 worldDirXZ, Func<bool> until, float timeout, bool expectTimeout = false)
        {
            LastStepTimedOut = false;
            float end = Time.time + timeout;
            while (Time.time < end)
            {
                if (until()) { _motor.ClearInputOverride(); yield break; }
                _motor.SetInputOverride(worldDirXZ, false);
                yield return new WaitForFixedUpdate();
            }
            Fail($"Hold {worldDirXZ}", expectTimeout);
        }

        public IEnumerator Switch(MatterState s)
        {
            _sm.TrySwitch(s);
            yield return new WaitForFixedUpdate();
            Assert.AreEqual(s, _sm.CurrentState, $"PlayerBot Switch({s}) refused or failed");
        }

        public IEnumerator WaitFor(Func<bool> condition, float timeout, string what, bool expectTimeout = false)
        {
            LastStepTimedOut = false;
            float end = Time.time + timeout;
            while (Time.time < end)
            {
                if (condition()) yield break;
                yield return new WaitForFixedUpdate();
            }
            Fail($"WaitFor {what}", expectTimeout);
        }
    }
}
