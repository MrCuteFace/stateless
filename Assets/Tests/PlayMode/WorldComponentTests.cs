using System;
using System.Collections;
using System.Reflection;
using NUnit.Framework;
using Stateless.Player;
using Stateless.World;
using UnityEngine;
using UnityEngine.TestTools;

namespace Stateless.Tests
{
    /// <summary>T18: HazardZone, DraftZone, CrateRail, SignalLamp/SignalGate wiring, using primitives and the real Player prefab.</summary>
    public class WorldComponentTests
    {
        private class TestSource : SignalSource { public void Set(bool v) { SetActive(v); } }

        private TestRoom _room;

        [TearDown]
        public void TearDown()
        {
            if (_room != null) _room.Destroy();
            _room = null;
        }

        private static void SetField(object target, string name, object value)
        {
            var f = target.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
            Assert.IsNotNull(f, "field " + name + " missing on " + target.GetType().Name);
            f.SetValue(target, value);
        }

        /// <summary>Builds a trigger zone while its GameObject is inactive so fields are set before Awake runs.</summary>
        private T MakeZone<T>(Vector3 centre, Vector3 size, Action<T> configure) where T : MonoBehaviour
        {
            var go = new GameObject(typeof(T).Name);
            go.SetActive(false);
            go.transform.SetParent(_room.Root.transform, false);
            go.transform.position = centre;
            var box = go.AddComponent<BoxCollider>();
            box.isTrigger = true;
            box.size = size;
            var comp = go.AddComponent<T>();
            configure(comp);
            go.SetActive(true);
            return comp;
        }

        private void Heater(HazardZone z, bool invert = false)
        {
            SetField(z, "convert", true);
            SetField(z, "convertFrom", MatterState.Liquid);
            SetField(z, "convertTo", MatterState.Gas);
            SetField(z, "killSolid", true);
            SetField(z, "deathMessage", "INCINERATED");
            SetField(z, "invertPower", invert);
        }

        private IEnumerator Setup()
        {
            _room = TestRooms.CreateWithPrefabPlayer(30f);
            yield return new WaitForSeconds(0.3f);
        }

        private static readonly Vector3 ZoneCentre = new Vector3(8f, 1.5f, 0f);
        private static readonly Vector3 ZoneSize = new Vector3(4f, 3f, 4f);
        private static readonly Vector3 InsideZone = new Vector3(8f, 0.05f, 0f);

        [UnityTest]
        public IEnumerator Heater_Converts_Liquid_To_Gas()
        {
            yield return Setup();
            var z = MakeZone<HazardZone>(ZoneCentre, ZoneSize, h => Heater(h));
            MatterState? to = null;
            z.Converted += (a, b) => to = b;
            var bot = new PlayerBot(_room.Player);
            yield return bot.Switch(MatterState.Liquid);
            _room.Motor.Teleport(InsideZone);
            yield return new WaitForSeconds(0.4f);
            Assert.AreEqual(MatterState.Gas, _room.StateMachine.CurrentState);
            Assert.AreEqual(MatterState.Gas, to);
        }

        [UnityTest]
        public IEnumerator Heater_Kills_Solid()
        {
            yield return Setup();
            var z = MakeZone<HazardZone>(ZoneCentre, ZoneSize, h => Heater(h));
            int kills = 0;
            z.Killed += () => kills++;
            _room.Motor.Teleport(InsideZone);
            yield return new WaitForSeconds(0.4f);
            Assert.GreaterOrEqual(kills, 1, "Killed never fired");
            Assert.IsTrue(_room.Player.GetComponent<PlayerRespawn>().IsDying);
        }

        [UnityTest]
        public IEnumerator Heater_InvertPower_Does_Nothing_When_Powered()
        {
            yield return Setup();
            var z = MakeZone<HazardZone>(ZoneCentre, ZoneSize, h => Heater(h, true));
            Assert.IsTrue(z.IsActive);
            z.SetPowered(true);
            Assert.IsFalse(z.IsActive);
            int kills = 0;
            z.Killed += () => kills++;
            var bot = new PlayerBot(_room.Player);
            _room.Motor.Teleport(InsideZone);
            yield return new WaitForSeconds(0.5f);
            Assert.AreEqual(0, kills);
            Assert.AreEqual(MatterState.Solid, _room.StateMachine.CurrentState);
            yield return bot.Switch(MatterState.Liquid);
            yield return new WaitForSeconds(0.4f);
            Assert.AreEqual(MatterState.Liquid, _room.StateMachine.CurrentState, "inactive heater converted the player");
        }

        [UnityTest]
        public IEnumerator Cooler_Converts_Gas_To_Liquid()
        {
            yield return Setup();
            MakeZone<HazardZone>(ZoneCentre, ZoneSize, h =>
            {
                SetField(h, "convert", true);
                SetField(h, "convertFrom", MatterState.Gas);
                SetField(h, "convertTo", MatterState.Liquid);
            });
            _room.StateMachine.ForceSwitch(MatterState.Gas);
            _room.Motor.Teleport(InsideZone);
            yield return new WaitForSeconds(0.4f);
            Assert.AreEqual(MatterState.Liquid, _room.StateMachine.CurrentState);
        }

        [UnityTest]
        public IEnumerator Drain_Kills_Liquid_Only()
        {
            yield return Setup();
            var z = MakeZone<HazardZone>(ZoneCentre, ZoneSize, h =>
            {
                SetField(h, "killLiquid", true);
                SetField(h, "deathMessage", "DOWN THE DRAIN");
            });
            int kills = 0;
            z.Killed += () => kills++;
            var bot = new PlayerBot(_room.Player);

            // Solid stays alive.
            _room.Motor.Teleport(InsideZone);
            yield return new WaitForSeconds(0.5f);
            Assert.AreEqual(0, kills, "drain killed Solid");

            // Gas stays alive.
            _room.StateMachine.ForceSwitch(MatterState.Gas);
            yield return new WaitForSeconds(0.4f);
            Assert.AreEqual(0, kills, "drain killed Gas");
            _room.StateMachine.ForceSwitch(MatterState.Solid);

            // Liquid dies.
            yield return bot.Switch(MatterState.Liquid);
            yield return new WaitForSeconds(0.4f);
            Assert.GreaterOrEqual(kills, 1, "drain did not kill Liquid");
        }

        [UnityTest]
        public IEnumerator Draft_Holds_Gas_Low_Then_Stops_When_Unpowered()
        {
            yield return Setup();
            var draft = MakeZone<DraftZone>(new Vector3(0f, 3f, 0f), new Vector3(8f, 6f, 8f), d => { });
            var ceiling = GameObject.CreatePrimitive(PrimitiveType.Cube);
            ceiling.transform.SetParent(_room.Root.transform, false);
            ceiling.transform.position = new Vector3(0f, 8.25f, 0f);
            ceiling.transform.localScale = new Vector3(30f, 0.5f, 30f);
            ceiling.layer = 7;
            Destroy(ceiling.GetComponent<MeshRenderer>());

            _room.StateMachine.ForceSwitch(MatterState.Gas);
            _room.Motor.SetInputOverride(Vector2.zero, true);
            float maxY = 0f;
            float t = 0f;
            while (t < 3f)
            {
                maxY = Mathf.Max(maxY, _room.Player.transform.position.y);
                t += Time.deltaTime;
                yield return null;
            }
            Assert.Less(maxY, 1f, "draft did not hold gas down, max y=" + maxY);

            draft.SetPowered(false);
            Assert.IsFalse(draft.IsRunning);
            yield return new WaitForSeconds(2f);
            Assert.Greater(_room.Player.transform.position.y, 1.5f, "gas did not rise after draft stopped");
            _room.Motor.ClearInputOverride();
        }

        private static void Destroy(UnityEngine.Object o) { UnityEngine.Object.Destroy(o); }

        [UnityTest]
        public IEnumerator Zone_Converts_When_Player_Switches_While_Standing_Still()
        {
            yield return Setup();
            MakeZone<HazardZone>(ZoneCentre, ZoneSize, h =>
            {
                SetField(h, "convert", true);
                SetField(h, "convertFrom", MatterState.Gas);
                SetField(h, "convertTo", MatterState.Liquid);
            });
            _room.Motor.Teleport(InsideZone);
            yield return new WaitForSeconds(0.5f);
            Assert.AreEqual(MatterState.Solid, _room.StateMachine.CurrentState);

            // Switch to Gas without moving: the collider resizes, no new enter event is guaranteed.
            _room.StateMachine.TrySwitch(MatterState.Gas);
            yield return new WaitForSeconds(0.5f);
            Assert.AreEqual(MatterState.Liquid, _room.StateMachine.CurrentState);
        }

        [UnityTest]
        public IEnumerator CrateRail_Clamps_At_Max_And_Crate_Moves_Back()
        {
            yield return Setup();
            var crate = GameObject.CreatePrimitive(PrimitiveType.Cube);
            crate.transform.SetParent(_room.Root.transform, false);
            crate.transform.position = new Vector3(0f, 0.5f, 10f);
            crate.layer = 8;
            var rb = crate.AddComponent<Rigidbody>();
            rb.mass = 20f;
            crate.SetActive(false);
            var rail = crate.AddComponent<CrateRail>();
            SetField(rail, "worldAxis", Vector3.right);
            SetField(rail, "minOffset", -1f);
            SetField(rail, "maxOffset", 2f);
            crate.SetActive(true);
            yield return new WaitForFixedUpdate();

            for (int i = 0; i < 100; i++)
            {
                rb.linearVelocity = new Vector3(8f, 0f, 3f);
                yield return new WaitForFixedUpdate();
            }
            float offset = crate.transform.position.x - 0f;
            Assert.AreEqual(2f, offset, 0.1f, "crate not clamped at max, offset=" + offset);
            Assert.AreEqual(10f, crate.transform.position.z, 0.05f, "crate left its rail sideways");

            for (int i = 0; i < 25; i++)
            {
                rb.linearVelocity = new Vector3(-4f, 0f, 0f);
                yield return new WaitForFixedUpdate();
            }
            Assert.Less(crate.transform.position.x - 0f, 1.0f, "crate could not move back from the end");
        }

        [UnityTest]
        public IEnumerator One_Gate_Drives_Two_Consumers()
        {
            yield return Setup();
            var srcGo = new GameObject("Source");
            srcGo.transform.SetParent(_room.Root.transform, false);
            var src = srcGo.AddComponent<TestSource>();

            var heater = MakeZone<HazardZone>(ZoneCentre, ZoneSize, h => SetField(h, "startActive", false));
            var draft = MakeZone<DraftZone>(new Vector3(-8f, 1.5f, 0f), ZoneSize, d => SetField(d, "startRunning", false));
            Assert.IsFalse(heater.IsActive);
            Assert.IsFalse(draft.IsRunning);

            var gateGo = new GameObject("Gate");
            gateGo.SetActive(false);
            gateGo.transform.SetParent(_room.Root.transform, false);
            var gate = gateGo.AddComponent<SignalGate>();
            SetField(gate, "sources", new SignalSource[] { src });
            SetField(gate, "consumers", new MonoBehaviour[] { heater, draft });
            gateGo.SetActive(true);
            yield return null;

            src.Set(true);
            Assert.IsTrue(gate.IsPowered);
            Assert.IsTrue(heater.IsActive, "heater not driven");
            Assert.IsTrue(draft.IsRunning, "draft not driven");

            src.Set(false);
            Assert.IsFalse(heater.IsActive);
            Assert.IsFalse(draft.IsRunning);
        }
    }
}
