using System.Collections;
using System.Reflection;
using NUnit.Framework;
using Stateless.Player;
using Stateless.World;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;

namespace Stateless.Tests
{
    /// <summary>T25: the real Chamber_04_Relay prefab, a test-made ChamberManager, driven by PlayerBot (PLAN 8.2).</summary>
    public class Chamber4Tests
    {
        private const string PrefabPath = "Assets/Prefabs/Chambers/Chamber_04_Relay.prefab";

        private TestRoom _room;
        private PlayerBot _bot;
        private GameObject _chamber;
        private ChamberManager _mgr;
        private ReleaseLever _lever;
        private SlidingDoor _door;
        private HazardZone _heater;
        private Carryable _fuse;
        private PlayerCarry _carry;

        [TearDown]
        public void TearDown()
        {
            // ResetCurrentChamber instantiates the replacement at scene root (outside the room): remove it.
            if (_mgr != null)
            {
                var slots = (ChamberManager.Slot[])typeof(ChamberManager).GetField("chambers", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(_mgr);
                if (slots != null && slots[3].instance != null && slots[3].instance != _chamber) Object.DestroyImmediate(slots[3].instance);
            }
            _mgr = null;
            if (_room != null) _room.Destroy();
            _room = null;
        }

        private static Vector3 W(float x, float y, float z) => new Vector3(x, y, z - 34f);

        private void Bind(GameObject chamber)
        {
            _lever = chamber.transform.Find("Lever_4").GetComponent<ReleaseLever>();
            _door = chamber.transform.Find("Door_4").GetComponent<SlidingDoor>();
            _heater = chamber.transform.Find("Heater_4").GetComponent<HazardZone>();
            _fuse = chamber.transform.Find("Fuse_4").GetComponent<Carryable>();
        }

        private GameObject Dummy(string name, Vector3 pos)
        {
            var g = new GameObject(name);
            g.transform.SetParent(_room.Root.transform, false);
            g.transform.position = pos;
            return g;
        }

        private IEnumerator Setup()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
            Assert.IsNotNull(prefab, "Chamber_04_Relay prefab missing; run Stateless/Build/Chamber 4");
            _room = TestRooms.CreateWithPrefabPlayer(40f);
            _chamber = Object.Instantiate(prefab, new Vector3(0f, 0f, -34f), Quaternion.identity, _room.Root.transform);

            // Stand-in for chamber 5: an empty instance and its checkpoint (index 4) just past the door.
            var next = Dummy("DummyChamber5", new Vector3(0f, 0f, -46f));
            var cp = new GameObject("Checkpoint") { layer = LayerMask.NameToLayer("Trigger") };
            cp.transform.SetParent(next.transform, false);
            cp.transform.localPosition = new Vector3(0f, 1.5f, -1.25f);
            var box = cp.AddComponent<BoxCollider>();
            box.isTrigger = true;
            box.size = new Vector3(4f, 3f, 1.5f);
            cp.AddComponent<Checkpoint>().ChamberIndex = 4;

            var go = new GameObject("Systems");
            go.SetActive(false);
            _mgr = go.AddComponent<ChamberManager>();
            var slots = new[]
            {
                new ChamberManager.Slot { prefab = null, instance = Dummy("DummyChamber1", Vector3.zero) },
                new ChamberManager.Slot { prefab = null, instance = Dummy("DummyChamber2", Vector3.zero) },
                new ChamberManager.Slot { prefab = null, instance = Dummy("DummyChamber3", Vector3.zero) },
                new ChamberManager.Slot { prefab = prefab, instance = _chamber },
                new ChamberManager.Slot { prefab = null, instance = next },
            };
            typeof(ChamberManager).GetField("chambers", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(_mgr, slots);
            go.SetActive(true);
            _mgr.SetCurrent(3);

            Bind(_chamber);
            _carry = _room.Player.GetComponent<PlayerCarry>();
            _bot = new PlayerBot(_room.Player);
            yield return null;
            _room.Motor.Teleport(_mgr.CurrentSpawnWorld);
            yield return new WaitForSeconds(0.4f);
        }

        private IEnumerator GasToLever()
        {
            yield return _bot.Switch(MatterState.Gas);
            yield return _bot.FlyTo(W(-3f, 2.8f, -6.5f));
            yield return _bot.FlyTo(W(-3f, 2.8f, -9.0f));
            yield return _bot.FlyTo(W(-4.5f, 1.2f, -10.8f));
            yield return _bot.WaitFor(() => _lever.IsActive && !_heater.IsActive, 3f, "Lever_4.IsActive && !Heater_4.IsActive");
        }

        [UnityTest]
        public IEnumerator Chamber4_Solvable()
        {
            yield return Setup();
            Assert.AreEqual(3, _mgr.CurrentIndex);
            Assert.IsFalse(_door.IsOpen);
            Assert.IsTrue(_heater.IsActive, "heater should start live");

            // PLAN 8.2.
            yield return GasToLever();
            yield return _bot.FlyTo(W(-4.6f, 0.7f, -9.4f));
            yield return _bot.Switch(MatterState.Solid);
            yield return _bot.MoveTo(W(-4.5f, 0f, -9.6f));
            Assert.IsTrue(_carry.TryPickup(), "pickup failed");
            yield return _bot.Switch(MatterState.Liquid);
            Assert.IsTrue(_carry.IsHolding, "Liquid dropped the fuse");
            yield return _bot.MoveTo(W(-5f, 0f, -9f));
            yield return _bot.MoveTo(W(-5f, 0f, -6.4f));
            yield return _bot.MoveTo(W(-5f, 0f, -4.5f));
            Assert.IsTrue(_carry.IsHolding, "fuse lost on the way out");
            yield return _bot.Switch(MatterState.Solid);
            yield return _bot.MoveTo(W(3f, 0f, -10.5f));
            Assert.IsTrue(_carry.TryApply(), "fuse not accepted");
            yield return _bot.WaitFor(() => _door.Progress > 0.8f, 4f, "Door_4 Progress > 0.8");
            yield return _bot.MoveTo(W(0f, 0f, -10.5f));
            yield return _bot.MoveTo(new Vector3(0f, 0f, -34f - 13.6f));
            Assert.AreEqual(4, _mgr.CurrentIndex, "fifth checkpoint not reached");
        }

        [UnityTest]
        public IEnumerator Chamber4_Heater_Blocks_Liquid_At_Slot()
        {
            yield return Setup();
            yield return _bot.Switch(MatterState.Liquid);
            yield return _bot.MoveTo(W(-5f, 0f, -4.5f));
            yield return _bot.MoveTo(W(-5f, 0f, -9f), 0.45f, 6f, expectTimeout: true);
            yield return new WaitForSeconds(0.3f);
            Assert.AreEqual(MatterState.Gas, _room.StateMachine.CurrentState, "heater should evaporate Liquid");
            Assert.Greater(_room.Player.transform.position.z, -34f - 8f, "player got inside the cage");
        }

        [UnityTest]
        public IEnumerator Chamber4_Gas_Cannot_Carry_Fuse()
        {
            yield return Setup();
            _room.Motor.Teleport(W(-4.5f, 0.1f, -9.6f));
            yield return new WaitForSeconds(0.4f);
            yield return _bot.Switch(MatterState.Gas);
            Assert.IsFalse(_carry.TryPickup(), "Gas picked up the fuse");
            yield return _bot.Switch(MatterState.Solid);
            Assert.IsTrue(_carry.TryPickup(), "Solid pickup failed");
            yield return _bot.Switch(MatterState.Gas);
            Assert.IsFalse(_carry.IsHolding, "Gas kept the fuse");
        }

        [UnityTest]
        public IEnumerator Chamber4_Reset_Restores_Fuse_And_Heater()
        {
            yield return Setup();
            Vector3 fuseStart = _fuse.transform.position;
            yield return GasToLever();
            _room.Motor.Teleport(W(-4.5f, 0.1f, -9.6f));
            yield return new WaitForSeconds(0.4f);
            yield return _bot.Switch(MatterState.Solid);
            Assert.IsTrue(_carry.TryPickup());
            yield return null;
            yield return null;

            _mgr.ResetCurrentChamber();
            yield return null;
            yield return null;
            var slots = (ChamberManager.Slot[])typeof(ChamberManager).GetField("chambers", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(_mgr);
            Assert.AreNotSame(_chamber, slots[3].instance, "chamber not re-instantiated");
            Bind(slots[3].instance);
            Assert.IsTrue(_heater.IsActive, "heater not live after reset");
            Assert.IsFalse(_lever.IsActive, "lever still pulled after reset");
            Assert.IsFalse(_carry.IsHolding);
            Assert.Less(Vector3.Distance(_fuse.transform.position, fuseStart), 0.05f, "fuse not back on plinth");
            Assert.IsFalse(_door.IsOpen);
        }

        [UnityTest, Explicit("Screenshots only")]
        public IEnumerator Capture_T25()
        {
            yield return UnityEditor.SceneManagement.EditorSceneManager.LoadSceneAsyncInPlayMode("Assets/Scenes/LookDev.unity",
                new UnityEngine.SceneManagement.LoadSceneParameters(UnityEngine.SceneManagement.LoadSceneMode.Single));
            yield return null;
            var cam = Camera.main;
            foreach (var n in new[] { "Divider", "Shell_Root" }) { var o = GameObject.Find(n); if (o != null) Object.Destroy(o); }
            yield return null;
            var chamber = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath));
            var pl = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Player/Player.prefab"), new Vector3(0f, 0.1f, -1.5f), Quaternion.identity);
            yield return new WaitForSeconds(1.5f);
            yield return new WaitForEndOfFrame();

            // Top-down: up on screen = -Z, right = -X.
            cam.fieldOfView = 40f;
            cam.transform.position = new Vector3(0f, 26f, -6f);
            cam.transform.rotation = Quaternion.Euler(90f, 180f, 0f);
            Shot(cam, "T25_c4_top");

            // Gameplay-style camera in the south half, looking at the cage and slot.
            pl.GetComponent<PlayerMotor>().Teleport(new Vector3(-3f, 0.1f, -3.5f));
            yield return new WaitForSeconds(1.0f);
            yield return new WaitForEndOfFrame();
            var p = pl.transform.position;
            cam.transform.position = p + new Vector3(0f, 8.3f, 7.6f);
            cam.transform.rotation = Quaternion.LookRotation(p + new Vector3(0f, 0.9f, -0.6f) - cam.transform.position);
            Shot(cam, "T25_c4_game");
            Object.Destroy(chamber); Object.Destroy(pl);
        }

        private static void Shot(Camera cam, string name)
        {
            var rt = new RenderTexture(1920, 1080, 24, RenderTextureFormat.ARGB32);
            cam.targetTexture = rt;
            cam.Render();
            RenderTexture.active = rt;
            var tex = new Texture2D(1920, 1080, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, 1920, 1080), 0, 0);
            tex.Apply();
            RenderTexture.active = null;
            cam.targetTexture = null;
            System.IO.Directory.CreateDirectory("Screenshots/WingA");
            System.IO.File.WriteAllBytes("Screenshots/WingA/" + name + ".png", tex.EncodeToPNG());
            Object.Destroy(rt); Object.Destroy(tex);
        }
    }
}
