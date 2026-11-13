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
    /// <summary>T24: the real Chamber_03_Updraft prefab, a test-made ChamberManager, driven by PlayerBot (PLAN 8.2).</summary>
    public class Chamber3Tests
    {
        private const string PrefabPath = "Assets/Prefabs/Chambers/Chamber_03_Updraft.prefab";

        private TestRoom _room;
        private PlayerBot _bot;
        private GameObject _chamber;
        private ChamberManager _mgr;
        private ReleaseLever _lever;
        private SlidingDoor _door;

        [TearDown]
        public void TearDown()
        {
            if (_room != null) _room.Destroy();
            _room = null;
        }

        private static Vector3 W(float x, float y, float z) => new Vector3(x, y, z - 22f);

        private IEnumerator Setup()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
            Assert.IsNotNull(prefab, "Chamber_03_Updraft prefab missing; run Stateless/Build/Chamber 3");
            _room = TestRooms.CreateWithPrefabPlayer(40f);
            _chamber = Object.Instantiate(prefab, new Vector3(0f, 0f, -22f), Quaternion.identity, _room.Root.transform);

            // Stand-in for chamber 4: an empty instance and its checkpoint (index 3) just past the door.
            var next = new GameObject("DummyChamber4");
            next.transform.SetParent(_room.Root.transform, false);
            next.transform.position = new Vector3(0f, 0f, -34f);
            var cp = new GameObject("Checkpoint") { layer = LayerMask.NameToLayer("Trigger") };
            cp.transform.SetParent(next.transform, false);
            cp.transform.localPosition = new Vector3(0f, 1.5f, -1.25f);
            var box = cp.AddComponent<BoxCollider>();
            box.isTrigger = true;
            box.size = new Vector3(4f, 3f, 1.5f);
            cp.AddComponent<Checkpoint>().ChamberIndex = 3;

            var go = new GameObject("Systems");
            go.SetActive(false);
            _mgr = go.AddComponent<ChamberManager>();
            var first = new GameObject("DummyChamber1");
            first.transform.SetParent(_room.Root.transform, false);
            var second = new GameObject("DummyChamber2");
            second.transform.SetParent(_room.Root.transform, false);
            var slots = new[]
            {
                new ChamberManager.Slot { prefab = null, instance = first },
                new ChamberManager.Slot { prefab = null, instance = second },
                new ChamberManager.Slot { prefab = prefab, instance = _chamber },
                new ChamberManager.Slot { prefab = null, instance = next },
            };
            typeof(ChamberManager).GetField("chambers", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(_mgr, slots);
            go.SetActive(true);
            _mgr.SetCurrent(2);

            _lever = _chamber.transform.Find("Lever_3").GetComponent<ReleaseLever>();
            _door = _chamber.transform.Find("Door_3").GetComponent<SlidingDoor>();
            _bot = new PlayerBot(_room.Player);
            yield return null;
            _room.Motor.Teleport(_mgr.CurrentSpawnWorld);
            yield return new WaitForSeconds(0.4f);
        }

        [UnityTest]
        public IEnumerator Chamber3_Solvable()
        {
            yield return Setup();
            Assert.AreEqual(2, _mgr.CurrentIndex);
            Assert.IsFalse(_door.IsOpen);

            // PLAN 8.2.
            yield return _bot.Switch(MatterState.Gas);
            yield return _bot.FlyTo(W(1f, 2.8f, -3.5f));
            yield return _bot.FlyTo(W(1f, 2.8f, -5.7f));
            yield return _bot.FlyTo(W(-0.5f, 2.9f, -10.75f));
            yield return _bot.FlyTo(W(3.6f, 2.9f, -10.75f));
            yield return _bot.WaitFor(() => _lever.IsActive, 3f, "Lever_3.IsActive");
            yield return _bot.FlyTo(W(0f, 1.0f, -10.6f));
            yield return _bot.Switch(MatterState.Solid);
            yield return _bot.WaitFor(() => _door.Progress > 0.8f, 4f, "Door_3 Progress > 0.8");
            yield return _bot.MoveTo(new Vector3(0f, 0f, -22f - 13.6f));
            Assert.AreEqual(3, _mgr.CurrentIndex, "fourth checkpoint not reached");
        }

        [UnityTest]
        public IEnumerator Chamber3_Draft_Condenses_Gas()
        {
            yield return Setup();
            yield return _bot.Switch(MatterState.Gas);
            yield return _bot.FlyTo(W(1f, 2.8f, -3.5f));
            yield return _bot.FlyTo(W(1f, 2.8f, -5.7f));
            // Straight line from the vent toward the lever runs through the draft column.
            yield return _bot.FlyTo(W(4f, 2.9f, -10.75f), 0.5f, 6f, expectTimeout: true);
            yield return _bot.WaitFor(() => _room.StateMachine.CurrentState == MatterState.Liquid, 4f, "condensed to Liquid");
            yield return new WaitForSeconds(0.5f);
            Assert.AreEqual(MatterState.Liquid, _room.StateMachine.CurrentState);
            Assert.Less(_room.Player.transform.position.y, 0.7f, "condensed Liquid should rest on the floor");
            Assert.IsFalse(_lever.IsActive);
        }

        [UnityTest]
        public IEnumerator Chamber3_Lever_Unreachable_As_Solid_Or_Liquid()
        {
            yield return Setup();
            // South half: Solid and Liquid cannot pass the divider (no floor opening).
            yield return _bot.MoveTo(W(1f, 0f, -7f), 0.45f, 6f, expectTimeout: true);
            Assert.Greater(_room.Player.transform.position.z, -27f, "Solid crossed the divider");
            yield return _bot.Switch(MatterState.Liquid);
            yield return _bot.MoveTo(W(1f, 0f, -7f), 0.45f, 6f, expectTimeout: true);
            Assert.Greater(_room.Player.transform.position.z, -27f, "Liquid crossed the divider");

            // North half: both fail to reach the lever on its 2.5 m pedestal.
            _room.Motor.Teleport(W(4f, 0.1f, -9f));
            yield return new WaitForSeconds(0.4f);
            yield return _bot.MoveTo(W(4f, 0f, -10.75f), 0.45f, 5f, expectTimeout: true);
            Assert.IsFalse(_lever.IsActive, "Liquid reached the lever");
            _room.Motor.Teleport(W(4f, 0.1f, -9f));
            yield return new WaitForSeconds(0.4f);
            yield return _bot.Switch(MatterState.Solid);
            yield return _bot.MoveTo(W(4f, 0f, -10.75f), 0.45f, 5f, expectTimeout: true);
            Assert.IsFalse(_lever.IsActive, "Solid reached the lever");
        }

        [UnityTest, Explicit("Screenshots only")]
        public IEnumerator Capture_T24()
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
            Shot(cam, "T24_c3_top");

            // Gameplay-style camera in the south half, looking at the vent wall.
            pl.GetComponent<PlayerMotor>().Teleport(new Vector3(1f, 0.1f, -2.5f));
            yield return new WaitForSeconds(1.0f);
            yield return new WaitForEndOfFrame();
            var p = pl.transform.position;
            cam.transform.position = p + new Vector3(0f, 8.3f, 7.6f);
            cam.transform.rotation = Quaternion.LookRotation(p + new Vector3(0f, 0.9f, -0.6f) - cam.transform.position);
            Shot(cam, "T24_c3_game");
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
