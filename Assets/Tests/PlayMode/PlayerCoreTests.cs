using System.Collections;
using NUnit.Framework;
using Stateless.Player;
using UnityEngine;
using UnityEngine.TestTools;

namespace Stateless.Tests
{
    public class PlayerCoreTests
    {
        private TestRoom _room;

        [TearDown]
        public void TearDown()
        {
            if (_room != null) _room.Destroy();
            _room = null;
        }

        private static float HSpeed(PlayerMotor m) { var v = m.Velocity; return new Vector2(v.x, v.z).magnitude; }

        [UnityTest]
        public IEnumerator Solid_Reaches_Waypoint()
        {
            _room = TestRooms.CreateFlatRoom(20f);
            yield return new WaitForFixedUpdate();
            var bot = new PlayerBot(_room.Player);
            float start = Time.time;
            yield return bot.MoveTo(new Vector3(8f, 0f, 0f), 0.45f, 4f);
            Assert.IsFalse(bot.LastStepTimedOut);
            Assert.Less(Time.time - start, 4f);
        }

        [UnityTest]
        public IEnumerator Solid_TopSpeed_Is_HardCap()
        {
            _room = TestRooms.CreateFlatRoom(80f);
            yield return new WaitForFixedUpdate();
            _room.Player.GetComponent<PlayerMotor>().Teleport(new Vector3(-35f, 0.05f, 0f));
            _room.Motor.SetInputOverride(new Vector2(1f, 0f), false);
            yield return new WaitForSeconds(2f);
            float s = HSpeed(_room.Motor);
            Debug.Log($"[T03] Solid top speed measured: {s:F3}");
            Assert.That(s, Is.InRange(8.8f, 9.8f));
        }

        [UnityTest]
        public IEnumerator Liquid_TopSpeed()
        {
            _room = TestRooms.CreateFlatRoom(120f);
            yield return new WaitForFixedUpdate();
            var bot = new PlayerBot(_room.Player);
            yield return bot.Switch(MatterState.Liquid);
            _room.Motor.Teleport(new Vector3(-55f, 0.05f, 0f));
            _room.Motor.SetInputOverride(new Vector2(1f, 0f), false);
            yield return new WaitForSeconds(2f);
            float s = HSpeed(_room.Motor);
            Debug.Log($"[T03] Liquid top speed measured: {s:F3}");
            Assert.That(s, Is.InRange(13.3f, 14.6f));
        }

        [UnityTest]
        public IEnumerator Gas_Rises_With_Override()
        {
            _room = TestRooms.CreateFlatRoom(20f);
            yield return new WaitForFixedUpdate();
            var bot = new PlayerBot(_room.Player);
            yield return bot.Switch(MatterState.Gas);
            _room.Motor.SetInputOverride(Vector2.zero, true);
            yield return new WaitForSeconds(2f);
            Debug.Log($"[T03] Gas y after 2s: {_room.Player.transform.position.y:F3}");
            Assert.Greater(_room.Player.transform.position.y, 2f);
        }

        [UnityTest]
        public IEnumerator Gas_ExternalAcceleration_Pushes_Down()
        {
            _room = TestRooms.CreateFlatRoom(20f);
            yield return new WaitForFixedUpdate();
            var bot = new PlayerBot(_room.Player);
            yield return bot.Switch(MatterState.Gas);
            _room.Motor.Teleport(new Vector3(0f, 8f, 0f));
            float startY = _room.Player.transform.position.y;
            float end = Time.time + 0.5f;
            while (Time.time < end)
            {
                _room.Motor.SetInputOverride(Vector2.zero, true);
                _room.Motor.AddExternalAcceleration(new Vector3(0f, -46f, 0f));
                yield return new WaitForFixedUpdate();
            }
            float y = _room.Player.transform.position.y;
            Debug.Log($"[T03] Gas y: {startY:F2} -> {y:F2}");
            Assert.Less(y, startY - 0.5f);
        }

        [UnityTest]
        public IEnumerator Switch_Refused_Under_Low_Ceiling()
        {
            _room = TestRooms.CreateFlatRoom(20f);
            yield return new WaitForFixedUpdate();
            var bot = new PlayerBot(_room.Player);
            yield return bot.Switch(MatterState.Liquid);
            // Slab underside at y = 1.0 (centre 1.25, thickness 0.5).
            TestRooms.CreateSlab(_room, new Vector3(0f, 1.25f, 0f), new Vector3(6f, 0.5f, 6f));
            _room.Motor.Teleport(new Vector3(0f, 0.05f, 0f));
            yield return new WaitForFixedUpdate();
            yield return new WaitForFixedUpdate();

            MatterState? refused = null;
            _room.StateMachine.SwitchRefused += s => refused = s;
            _room.StateMachine.TrySwitch(MatterState.Solid);
            yield return new WaitForFixedUpdate();

            Assert.AreEqual(MatterState.Liquid, _room.StateMachine.CurrentState);
            Assert.AreEqual(MatterState.Solid, refused, "SwitchRefused did not fire");
        }
    }
}
