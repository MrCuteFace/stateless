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
    /// <summary>T23: the real Chamber_02_Seepage prefab, a test-made ChamberManager, driven by PlayerBot (PLAN 8.2).</summary>
    public class Chamber2Tests
    {
        private const string PrefabPath = "Assets/Prefabs/Chambers/Chamber_02_Seepage.prefab";

        private TestRoom _room;
        private PlayerBot _bot;
        private GameObject _chamber;
        private ChamberManager _mgr;
        private LiquidSocket _socket;
        private HazardZone _drain;
        private SlidingDoor _door;

        [TearDown]
        public void TearDown()
        {
            if (_room != null) _room.Destroy();
            _room = null;
        }

        private IEnumerator Setup()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
            Assert.IsNotNull(prefab, "Chamber_02_Seepage prefab missing; run Stateless/Build/Chamber 2");
            _room = TestRooms.CreateWithPrefabPlayer(40f);
            _chamber = Object.Instantiate(prefab, new Vector3(0f, 0f, -10f), Quaternion.identity, _room.Root.transform);

            // Stand-in for chamber 3: an empty instance and its checkpoint (index 1) just past the door.
            var next = new GameObject("DummyChamber3");
            next.transform.SetParent(_room.Root.transform, false);
            next.transform.position = new Vector3(0f, 0f, -22f);
            var cp = new GameObject("Checkpoint") { layer = LayerMask.NameToLayer("Trigger") };
            cp.transform.SetParent(next.transform, false);
            cp.transform.localPosition = new Vector3(0f, 1.5f, -1.25f);
            var box = cp.AddComponent<BoxCollider>();
            box.isTrigger = true;
            box.size = new Vector3(4f, 3f, 1.5f);
            cp.AddComponent<Checkpoint>().ChamberIndex = 2;

            var go = new GameObject("Systems");
            go.SetActive(false);
            _mgr = go.AddComponent<ChamberManager>();
            var first = new GameObject("DummyChamber1");
            first.transform.SetParent(_room.Root.transform, false);
            var slots = new[]
            {
                new ChamberManager.Slot { prefab = null, instance = first },
                new ChamberManager.Slot { prefab = prefab, instance = _chamber },
                new ChamberManager.Slot { prefab = null, instance = next },
            };
            typeof(ChamberManager).GetField("chambers", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(_mgr, slots);
            go.SetActive(true);
            _mgr.SetCurrent(1);

            _socket = _chamber.transform.Find("Socket_2").GetComponent<LiquidSocket>();
            _drain = _chamber.transform.Find("Drain_2").GetComponent<HazardZone>();
            _door = _chamber.transform.Find("Door_2").GetComponent<SlidingDoor>();
            _bot = new PlayerBot(_room.Player);
            yield return null;
            _room.Motor.Teleport(_mgr.CurrentSpawnWorld);
            yield return new WaitForSeconds(0.4f);
        }

        [UnityTest]
        public IEnumerator Chamber2_Solvable()
        {
            yield return Setup();
            Assert.AreEqual(1, _mgr.CurrentIndex);
            Assert.IsFalse(_door.IsOpen);
            Vector3 W(float x, float z) => new Vector3(x, 0f, z - 10f);

            // PLAN 8.2, route B.
            yield return _bot.Switch(MatterState.Liquid);
            yield return _bot.MoveTo(W(3f, -4.5f));
            yield return _bot.MoveTo(W(3f, -7.4f));
            yield return _bot.Switch(MatterState.Solid);
            yield return _bot.MoveTo(W(-2.5f, -8f));
            yield return _bot.MoveTo(W(-4f, -8f));
            yield return _bot.Switch(MatterState.Liquid);
            yield return _bot.WaitFor(() => _socket.IsActive, 2f, "Socket_2.IsActive");
            yield return _bot.Switch(MatterState.Solid);
            yield return _bot.WaitFor(() => _door.Progress > 0.8f, 4f, "Door_2 Progress > 0.8");
            yield return _bot.MoveTo(W(-1.5f, -11f));
            yield return _bot.MoveTo(W(0f, -11.2f));
            yield return _bot.MoveTo(W(0f, -13.6f));
            Assert.AreEqual(2, _mgr.CurrentIndex, "third checkpoint not reached");
        }

        [UnityTest]
        public IEnumerator Chamber2_Drain_Kills_Liquid_Not_Solid()
        {
            yield return Setup();
            var respawn = _room.Player.GetComponent<PlayerRespawn>();
            var onDrain = new Vector3(0.5f, 0.1f, -18.1f);

            // Solid walks over the gutter unharmed.
            _room.Motor.Teleport(onDrain);
            yield return new WaitForSeconds(0.8f);
            Assert.IsFalse(respawn.IsDying, "Solid was killed by the drain");
            Assert.AreEqual(MatterState.Solid, _room.StateMachine.CurrentState);

            // Liquid dies and respawns at the checkpoint as Solid.
            _room.Motor.Teleport(_mgr.CurrentSpawnWorld);
            yield return new WaitForSeconds(0.3f);
            yield return _bot.Switch(MatterState.Liquid);
            bool died = false;
            respawn.Died += _ => died = true;
            _room.Motor.Teleport(onDrain);
            yield return _bot.WaitFor(() => died, 2f, "drain death");
            yield return _bot.WaitFor(() => !respawn.IsDying, 3f, "respawn finished");
            Assert.AreEqual(MatterState.Solid, _room.StateMachine.CurrentState);
            Assert.Less(Vector3.Distance(_room.Player.transform.position, _mgr.CurrentSpawnWorld), 1.5f, "not respawned at checkpoint");
        }

        [UnityTest]
        public IEnumerator Chamber2_Solid_And_Gas_Cannot_Cross_Divider()
        {
            yield return Setup();
            // Divider centre line z = -16 (world). Try the slot column and a plain wall column.
            yield return _bot.MoveTo(new Vector3(3f, 0f, -17f), 0.45f, 8f, expectTimeout: true);
            Assert.Greater(_room.Player.transform.position.z, -16f, "Solid crossed the divider (slot)");
            yield return _bot.MoveTo(new Vector3(-1f, 0f, -17f), 0.45f, 8f, expectTimeout: true);
            Assert.Greater(_room.Player.transform.position.z, -16f, "Solid crossed the divider (wall)");

            _room.Motor.Teleport(new Vector3(3f, 0.1f, -14.5f));
            yield return new WaitForSeconds(0.3f);
            yield return _bot.Switch(MatterState.Gas);
            yield return _bot.MoveTo(new Vector3(3f, 0f, -17f), 0.45f, 6f, expectTimeout: true);
            Assert.Greater(_room.Player.transform.position.z, -16f, "Gas crossed the divider (slot)");
            yield return _bot.MoveTo(new Vector3(-1f, 0f, -17f), 0.45f, 6f, expectTimeout: true);
            Assert.Greater(_room.Player.transform.position.z, -16f, "Gas crossed the divider (wall)");
        }

        [UnityTest, Explicit("Screenshots only")]
        public IEnumerator Capture_T23()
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
            Shot(cam, "T23_c2_top");

            // Gameplay-style camera (as T16Capture). The real CameraOccluderFade hides the near wall; chamber 2 has no south wall.
            pl.GetComponent<PlayerMotor>().Teleport(new Vector3(2.5f, 0.1f, -3.2f));
            yield return new WaitForSeconds(1.0f);
            yield return new WaitForEndOfFrame();
            var p = pl.transform.position;
            cam.transform.position = p + new Vector3(0f, 8.3f, 7.6f);
            cam.transform.rotation = Quaternion.LookRotation(p + new Vector3(0f, 0.9f, -0.6f) - cam.transform.position);
            Shot(cam, "T23_c2_game");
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
