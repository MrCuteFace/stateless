using System.Collections;
using NUnit.Framework;
using Stateless.Player;
using Stateless.World;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;

namespace Stateless.Tests
{
    /// <summary>Regression tests of the real Player prefab against the real kit prefabs (PLAN 0.3/0.4, T17).</summary>
    public class PlayerPrefabTests
    {
        private TestRoom _room;
        private PlayerBot _bot;

        [TearDown]
        public void TearDown()
        {
            if (_room != null) _room.Destroy();
            _room = null;
        }

        private static GameObject Spawn(TestRoom room, string kit, Vector3 pos, float yaw = 0f)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Kit/" + kit + ".prefab");
            Assert.IsNotNull(prefab, kit + " missing");
            var go = (GameObject)Object.Instantiate(prefab, pos, Quaternion.Euler(0f, yaw, 0f));
            go.transform.SetParent(room.Root.transform, true);
            return go;
        }

        private static void Flank(TestRoom room, string centrePrefab, float z)
        {
            Spawn(room, centrePrefab, new Vector3(0f, 0f, z));
            foreach (float x in new[] { 4f, -4f, 8f, -8f, 12f, -12f })
                Spawn(room, "Wall_4m", new Vector3(x, 0f, z));
        }

        private static void Ceiling(TestRoom room)
        {
            var c = GameObject.CreatePrimitive(PrimitiveType.Cube);
            c.name = "Ceiling";
            c.transform.SetParent(room.Root.transform, false);
            c.transform.position = new Vector3(0f, 4.25f, 0f);
            c.transform.localScale = new Vector3(40f, 0.5f, 40f);
            c.layer = 7;
            Object.Destroy(c.GetComponent<MeshRenderer>());
        }

        // Wall at z = -5; player starts at z = +1 on the near (south) side.
        private IEnumerator Setup(string wallPrefab)
        {
            _room = TestRooms.CreateWithPrefabPlayer(40f);
            Flank(_room, wallPrefab, -5f);
            Ceiling(_room);
            _room.Motor.Teleport(new Vector3(0f, 0.05f, 1f));
            _bot = new PlayerBot(_room.Player);
            yield return new WaitForSeconds(0.4f);
        }

        private float Z { get { return _room.Player.transform.position.z; } }
        private float Y { get { return _room.Player.transform.position.y; } }

        [UnityTest]
        public IEnumerator Liquid_Passes_Slot()
        {
            yield return Setup("Wall_Slot_2m");
            yield return _bot.Switch(MatterState.Liquid);
            yield return _bot.MoveTo(new Vector3(0f, 0f, -8f), 0.6f, 8f);
            Assert.Less(Z, -6f, "liquid did not get through the slot, z=" + Z);
        }

        [UnityTest]
        public IEnumerator Solid_Blocked_By_Slot()
        {
            yield return Setup("Wall_Slot_2m");
            yield return _bot.Hold(new Vector2(0f, -1f), () => false, 3f, expectTimeout: true);
            Assert.Greater(Z, -4.6f, "solid got into/through the slot, z=" + Z);
        }

        [UnityTest]
        public IEnumerator Gas_Blocked_By_Slot()
        {
            yield return Setup("Wall_Slot_2m");
            yield return _bot.Switch(MatterState.Gas);
            yield return _bot.Hold(new Vector2(0f, -1f), () => false, 3f, expectTimeout: true);
            Assert.Greater(Z, -4.6f, "gas slipped through the slot, z=" + Z + " y=" + Y);
        }

        [UnityTest]
        public IEnumerator Gas_Passes_Vent()
        {
            yield return Setup("Wall_Vent_2m");
            yield return _bot.Switch(MatterState.Gas);
            yield return _bot.FlyTo(new Vector3(0f, 2.8f, 0.5f), 0.5f, 10f);
            yield return _bot.FlyTo(new Vector3(0f, 2.8f, -8f), 0.7f, 10f);
            Assert.Less(Z, -6f, "gas did not pass the vent, z=" + Z + " y=" + Y);
        }

        [UnityTest]
        public IEnumerator Liquid_Cannot_Reach_Vent()
        {
            yield return Setup("Wall_Vent_2m");
            yield return _bot.Switch(MatterState.Liquid);
            yield return _bot.Hold(new Vector2(0f, -1f), () => false, 3f, expectTimeout: true);
            Assert.Greater(Z, -4.6f, "liquid got through the vent wall, z=" + Z);
            Assert.Less(Y, 0.5f, "liquid climbed, y=" + Y);
        }

        [UnityTest]
        public IEnumerator Solid_Cannot_Jump_Onto_Pedestal()
        {
            _room = TestRooms.CreateWithPrefabPlayer(40f);
            Spawn(_room, "Pedestal_2", new Vector3(0f, 0f, -4f));
            _room.Motor.Teleport(new Vector3(0f, 0.05f, 0f));
            _bot = new PlayerBot(_room.Player);
            yield return new WaitForSeconds(0.4f);
            float maxY = 0f;
            float end = Time.time + 3f;
            _room.Motor.SetInputOverride(new Vector2(0f, -1f), false);
            int n = 0;
            while (Time.time < end)
            {
                if (++n % 20 == 0) _room.Motor.QueueJump();
                maxY = Mathf.Max(maxY, Y);
                yield return new WaitForFixedUpdate();
            }
            _room.Motor.ClearInputOverride();
            Assert.Less(maxY, 2.0f, "solid got on top of the 2.5 m pedestal, maxY=" + maxY);
            Assert.Greater(Z, -3.5f, "solid is inside the pedestal, z=" + Z);
        }

        [UnityTest]
        public IEnumerator Liquid_Carries_Object_Through_Slot()
        {
            yield return Setup("Wall_Slot_2m");
            var obj = GameObject.CreatePrimitive(PrimitiveType.Cube);
            obj.transform.SetParent(_room.Root.transform, false);
            obj.transform.localScale = Vector3.one * 0.4f;
            obj.transform.position = new Vector3(0f, 0.3f, 0.2f);
            obj.layer = 8;
            obj.AddComponent<Rigidbody>();
            obj.AddComponent<Carryable>();
            yield return new WaitForSeconds(0.3f);

            var carry = _room.Player.GetComponent<PlayerCarry>();
            Assert.IsNotNull(carry, "Player prefab has no PlayerCarry");
            Assert.IsTrue(carry.TryPickup(), "could not pick up");
            yield return _bot.Switch(MatterState.Liquid);
            Assert.IsTrue(carry.IsHolding, "liquid switch dropped the object");
            yield return _bot.MoveTo(new Vector3(0f, 0f, -8f), 0.6f, 8f);
            yield return new WaitForFixedUpdate();
            yield return null;
            Assert.IsTrue(carry.IsHolding, "no longer holding");
            Assert.Less(Z, -6f, "player did not pass, z=" + Z);
            Assert.Less(obj.transform.position.z, -6f, "carried object left behind, z=" + obj.transform.position.z);
        }
    }
}
