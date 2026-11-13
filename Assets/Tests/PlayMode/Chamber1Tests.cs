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
    /// <summary>T22: the real Chamber_01_Intake prefab, a test-made ChamberManager, driven by PlayerBot (PLAN 8.2).</summary>
    public class Chamber1Tests
    {
        private const string PrefabPath = "Assets/Prefabs/Chambers/Chamber_01_Intake.prefab";

        private TestRoom _room;
        private PlayerBot _bot;
        private GameObject _chamber;
        private ChamberManager _mgr;
        private PressurePlate _plate;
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
            Assert.IsNotNull(prefab, "Chamber_01_Intake prefab missing; run Stateless/Build/Chamber 1");
            _room = TestRooms.CreateWithPrefabPlayer(40f);
            _chamber = Object.Instantiate(prefab, Vector3.zero, Quaternion.identity, _room.Root.transform);

            // Stand-in for chamber 2: an empty instance and its checkpoint (index 1) just past the door.
            var next = new GameObject("DummyChamber2");
            next.transform.SetParent(_room.Root.transform, false);
            next.transform.position = new Vector3(0f, 0f, -10f);
            var cp = new GameObject("Checkpoint") { layer = LayerMask.NameToLayer("Trigger") };
            cp.transform.SetParent(next.transform, false);
            cp.transform.localPosition = new Vector3(0f, 1.5f, -1.25f);
            var box = cp.AddComponent<BoxCollider>();
            box.isTrigger = true;
            box.size = new Vector3(4f, 3f, 1.5f);
            cp.AddComponent<Checkpoint>().ChamberIndex = 1;

            var go = new GameObject("Systems");
            go.SetActive(false);
            _mgr = go.AddComponent<ChamberManager>();
            var slots = new[]
            {
                new ChamberManager.Slot { prefab = prefab, instance = _chamber },
                new ChamberManager.Slot { prefab = null, instance = next },
            };
            typeof(ChamberManager).GetField("chambers", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(_mgr, slots);
            go.SetActive(true);

            _plate = _chamber.transform.Find("Plate_1").GetComponent<PressurePlate>();
            _door = _chamber.transform.Find("Door_1").GetComponent<SlidingDoor>();
            _bot = new PlayerBot(_room.Player);
            yield return null;
            _room.Motor.Teleport(_mgr.CurrentSpawnWorld);
            yield return new WaitForSeconds(0.4f);
        }

        [UnityTest]
        public IEnumerator Chamber1_Solvable()
        {
            yield return Setup();
            Assert.AreEqual(0, _mgr.CurrentIndex);
            Assert.IsFalse(_door.IsOpen);

            yield return _bot.MoveTo(new Vector3(5.0f, 0f, -2.0f));
            yield return _bot.MoveTo(new Vector3(5.0f, 0f, -4.0f));
            yield return _bot.Hold(new Vector2(-1f, 0f), () => _plate.IsActive, 8f);
            Assert.IsTrue(_plate.IsActive, "crate did not press the plate");
            yield return _bot.WaitFor(() => _door.Progress > 0.8f, 4f, "Door_1 Progress > 0.8");
            yield return _bot.MoveTo(new Vector3(0f, 0f, -8.5f));
            yield return _bot.MoveTo(new Vector3(0f, 0f, -11.6f));
            Assert.AreEqual(1, _mgr.CurrentIndex, "second checkpoint not reached");
        }

        [UnityTest]
        public IEnumerator Chamber1_Door_Closes_When_Player_Leaves_Plate()
        {
            yield return Setup();
            yield return _bot.MoveTo(new Vector3(-4.2f, 0f, -4f), 0.4f);
            yield return _bot.WaitFor(() => _plate.IsActive, 2f, "player on plate");
            yield return _bot.WaitFor(() => _door.IsOpen, 2f, "Door_1 IsOpen");

            // Run for the door: leaving the plate closes it before the player gets there.
            yield return _bot.MoveTo(new Vector3(0f, 0f, -11.6f), 0.45f, 6f, expectTimeout: true);
            Assert.IsTrue(_bot.LastStepTimedOut, "player got through the door after leaving the plate");
            Assert.IsFalse(_plate.IsActive);
            Assert.IsFalse(_door.IsOpen);
            Assert.Greater(_room.Player.transform.position.z, -10f, "player passed the door line");
            Assert.AreEqual(0, _mgr.CurrentIndex);
        }

        [UnityTest, Explicit("Screenshots only")]
        public IEnumerator Capture_T22()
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
            cam.transform.position = new Vector3(0f, 22f, -5f);
            cam.transform.rotation = Quaternion.Euler(90f, 180f, 0f);
            Shot(cam, "T22_c1_top");

            // Gameplay-style camera (as T16Capture). The real CameraOccluderFade hides the near wall; emulate by hiding the south wall.
            foreach (var r in chamber.transform.Find("Shell/Wall_South").GetComponentsInChildren<Renderer>()) r.enabled = false;
            pl.GetComponent<PlayerMotor>().Teleport(new Vector3(0.5f, 0.1f, -4.8f));
            yield return new WaitForSeconds(1.0f);
            yield return new WaitForEndOfFrame();
            var p = pl.transform.position;
            cam.transform.position = p + new Vector3(0f, 8.3f, 7.6f);
            cam.transform.rotation = Quaternion.LookRotation(p + new Vector3(0f, 0.9f, -0.6f) - cam.transform.position);
            Shot(cam, "T22_c1_game");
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
