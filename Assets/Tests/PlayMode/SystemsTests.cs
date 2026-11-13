using System.Collections;
using System.Reflection;
using NUnit.Framework;
using Stateless.Cameras;
using Stateless.Player;
using Stateless.World;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;

namespace Stateless.Tests
{
    /// <summary>T19: ChamberManager, Checkpoint, PlayerRespawn with two dummy chamber prefabs created at test time.</summary>
    public class SystemsTests
    {
        private const string TmpDir = "Assets/_TmpSystemsTests";

        private TestRoom _room;
        private ChamberManager _mgr;
        private GameObject[] _instances;
        private GameObject _held;

        [TearDown]
        public void TearDown()
        {
            if (_room != null) _room.Destroy();
            _room = null;
            if (_mgr != null)
            {
                foreach (var sl in (ChamberManager.Slot[])typeof(ChamberManager).GetField("chambers", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(_mgr))
                    if (sl != null && sl.instance != null) Object.DestroyImmediate(sl.instance);
                Object.DestroyImmediate(_mgr.gameObject);
                _mgr = null;
            }
            if (_instances != null) foreach (var i in _instances) if (i != null) Object.DestroyImmediate(i);
            _instances = null;
            if (_held != null) Object.DestroyImmediate(_held);
            _held = null;
            if (AssetDatabase.IsValidFolder(TmpDir)) AssetDatabase.DeleteAsset(TmpDir);
        }

        private static GameObject MakePrefab(string name, int index)
        {
            if (!AssetDatabase.IsValidFolder(TmpDir)) AssetDatabase.CreateFolder("Assets", "_TmpSystemsTests");
            var root = new GameObject(name);
            var crate = GameObject.CreatePrimitive(PrimitiveType.Cube);
            crate.name = "Crate";
            crate.transform.SetParent(root.transform, false);
            crate.transform.localPosition = new Vector3(3f, 0.5f, -5f);
            crate.AddComponent<Rigidbody>();

            var plate = new GameObject("Plate");
            plate.transform.SetParent(root.transform, false);
            plate.transform.localPosition = new Vector3(-3f, 0.5f, -5f);
            var pc = plate.AddComponent<BoxCollider>();
            pc.isTrigger = true;
            pc.size = new Vector3(2f, 1f, 2f);
            plate.AddComponent<PressurePlate>();

            var cp = new GameObject("Checkpoint");
            cp.transform.SetParent(root.transform, false);
            cp.transform.localPosition = new Vector3(0f, 1.5f, -1.5f);
            var bc = cp.AddComponent<BoxCollider>();
            bc.isTrigger = true;
            bc.size = new Vector3(4f, 3f, 1f);
            cp.AddComponent<Checkpoint>().ChamberIndex = index;

            var prefab = PrefabUtility.SaveAsPrefabAsset(root, TmpDir + "/" + name + ".prefab");
            Object.DestroyImmediate(root);
            return prefab;
        }

        private IEnumerator Setup()
        {
            {   // Guard: nothing from an earlier test may still be in the physics scene (a coincident crate kicks the fresh one).
                string leaks = "";
                foreach (var rb in Object.FindObjectsByType<Rigidbody>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                    leaks += " " + rb.name + "@" + rb.position + "(scene " + rb.gameObject.scene.name + ")";
                Assert.AreEqual("", leaks, "leaked rigidbodies before Setup:");
            }
            _room = TestRooms.CreateWithPrefabPlayer(30f);
            var prefabs = new[] { MakePrefab("DummyA", 0), MakePrefab("DummyB", 1) };
            _instances = new[]
            {
                Object.Instantiate(prefabs[0], Vector3.zero, Quaternion.identity),
                Object.Instantiate(prefabs[1], new Vector3(0f, 0f, -12f), Quaternion.identity),
            };

            var go = new GameObject("Systems");
            go.SetActive(false);
            _mgr = go.AddComponent<ChamberManager>();
            var slots = new ChamberManager.Slot[2];
            for (int i = 0; i < 2; i++)
                slots[i] = new ChamberManager.Slot { prefab = prefabs[i], instance = _instances[i] };
            var f = typeof(ChamberManager).GetField("chambers", BindingFlags.Instance | BindingFlags.NonPublic);
            f.SetValue(_mgr, slots);
            go.SetActive(true);
            yield return null;
            _room.Motor.Teleport(_mgr.CurrentSpawnWorld);
            yield return new WaitForFixedUpdate();
        }

        [UnityTest]
        public IEnumerator EnteringSecondCheckpointChangesCurrentIndex()
        {
            yield return Setup();
            Assert.AreEqual(0, _mgr.CurrentIndex);
            int changed = -1;
            _mgr.ChamberChanged += i => changed = i;
            _room.Motor.Teleport(new Vector3(0f, 0.1f, -13.5f));
            for (int i = 0; i < 20 && _mgr.CurrentIndex != 1; i++) yield return new WaitForFixedUpdate();
            Assert.AreEqual(1, _mgr.CurrentIndex);
            Assert.AreEqual(1, changed);
        }

        [UnityTest]
        public IEnumerator KillRespawnsAtCurrentSpawnAsSolidWithinTwelveTenths()
        {
            yield return Setup();
            _mgr.SetCurrent(1);
            var respawn = _room.Player.GetComponent<PlayerRespawn>();
            _room.StateMachine.ForceSwitch(MatterState.Liquid);
            _room.Motor.Teleport(new Vector3(5f, 0.1f, -5f));
            yield return new WaitForFixedUpdate();

            respawn.Kill("TEST");
            Assert.IsTrue(respawn.IsDying);
            Assert.IsFalse(_room.Motor.InputEnabled);
            float t = 0f;
            while (respawn.IsDying && t < 1.2f) { t += Time.deltaTime; yield return null; }
            Assert.IsFalse(respawn.IsDying, "respawned within 1.2 s");
            Assert.AreEqual(MatterState.Solid, _room.StateMachine.CurrentState);
            Assert.IsTrue(_room.Motor.InputEnabled);
            Vector3 spawn = _mgr.CurrentSpawnWorld;
            Assert.Less(Vector2.Distance(new Vector2(_room.Player.transform.position.x, _room.Player.transform.position.z),
                new Vector2(spawn.x, spawn.z)), 0.5f);
        }

        [UnityTest]
        public IEnumerator ResetRestoresMovedCrateAndDropsHeldObject()
        {
            yield return Setup();
            var held = _held = GameObject.CreatePrimitive(PrimitiveType.Cube);
            held.transform.localScale = Vector3.one * 0.4f;
            held.AddComponent<Rigidbody>();
            held.AddComponent<Carryable>();
            held.transform.position = _room.Player.transform.position + new Vector3(0f, 0.5f, -0.6f);
            var carry = _room.Player.GetComponent<PlayerCarry>();
            yield return new WaitForFixedUpdate();
            Assert.IsTrue(carry.TryPickup(), "pickup precondition");

            var oldCrate = _instances[0].transform.Find("Crate");
            Vector3 origin = new Vector3(3f, 0.5f, -5f); // prefab-defined position
            oldCrate.position += new Vector3(2f, 0f, 1f);
            var oldInstance = _instances[0];

            _mgr.ResetCurrentChamber();
            Assert.IsFalse(carry.IsHolding, "held object dropped");
            var slots = (ChamberManager.Slot[])typeof(ChamberManager).GetField("chambers", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(_mgr);
            var fresh = slots[0].instance;
            Assert.IsNotNull(fresh, "new chamber instance");
            Assert.AreNotSame(oldInstance, fresh);
            var freshCrate = fresh.transform.Find("Crate");
            var freshRb = freshCrate.GetComponent<Rigidbody>();
            // 1) Deterministic part: the instant after the reset the crate is exactly at its authored (prefab) pose.
            Assert.Less(Vector3.Distance(freshCrate.position, origin), 0.001f, "fresh crate not at its authored pose right after reset");
            string diag = " player=" + _room.Player.transform.position + " held=" + held.transform.position;
            foreach (var c in Physics.OverlapBox(freshCrate.position, Vector3.one * 0.6f)) diag += " ovl:" + c.name + "@" + c.transform.position;
            foreach (var rb in Object.FindObjectsByType<Rigidbody>(FindObjectsSortMode.None)) diag += " rb:" + rb.name + "@" + rb.position + (rb.isKinematic ? "K" : "");

            // 2) Physics part: let the crate come to rest (a frame hitch can make it settle against the floor for a few steps)
            //    and require that it rests where it was authored. Waiting for rest is what removes the timing dependence.
            string trace = "";
            float end = Time.time + 2f;
            int frames = 0;
            while (frames < 3 || (freshRb.linearVelocity.sqrMagnitude > 1e-4f && Time.time < end))
            {
                yield return new WaitForFixedUpdate();
                frames++;
                if (frames <= 6) trace += $" f{frames}:pos={freshCrate.position} v={freshRb.linearVelocity}";
            }
            Assert.Less(Vector3.Distance(freshCrate.position, origin), 0.05f, "crate rests away from its authored pose; TRACE" + trace + diag);
            Assert.IsTrue(oldInstance == null, "old instance destroyed");
        }

        [UnityTest]
        public IEnumerator DestroyingChamberRaisesNoExceptionInOccluderFadeOrPlate()
        {
            yield return Setup();
            var camGo = new GameObject("Cam");
            camGo.AddComponent<Camera>();
            camGo.transform.position = new Vector3(0f, 6f, 6f);
            camGo.transform.LookAt(_room.Player.transform.position);
            var fade = camGo.AddComponent<CameraOccluderFade>();
            typeof(CameraOccluderFade).GetField("target", BindingFlags.Instance | BindingFlags.NonPublic)
                .SetValue(fade, _room.Player.transform);

            _room.Motor.Teleport(new Vector3(-3f, 0.1f, -5f));
            yield return new WaitForSeconds(0.3f);
            _mgr.ResetCurrentChamber();
            for (int i = 0; i < 10; i++) yield return null;
            yield return new WaitForSeconds(0.2f);
            // Unity fails the test on any logged exception/error.
            Assert.Pass();
        }
    }
}
