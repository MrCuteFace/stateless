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
    /// <summary>T26: the real Chamber_05_Junction prefab, a test-made ChamberManager, driven by PlayerBot (PLAN 8.2).</summary>
    public class Chamber5Tests
    {
        private const string PrefabPath = "Assets/Prefabs/Chambers/Chamber_05_Junction.prefab";

        private TestRoom _room;
        private PlayerBot _bot;
        private GameObject _chamber;
        private ChamberManager _mgr;
        private PressurePlate _plate;
        private LiquidSocket _socket;
        private ReleaseLever _lever;
        private DraftZone _fan;
        private SlidingDoor _shutter;
        private SlidingDoor _door;

        [TearDown]
        public void TearDown()
        {
            // ResetCurrentChamber instantiates the replacement at scene root (outside the room): remove it.
            if (_mgr != null)
            {
                var slots = (ChamberManager.Slot[])typeof(ChamberManager).GetField("chambers", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(_mgr);
                if (slots != null && slots[4].instance != null && slots[4].instance != _chamber) Object.DestroyImmediate(slots[4].instance);
            }
            _mgr = null;
            if (_room != null) _room.Destroy();
            _room = null;
        }

        private static Vector3 W(float x, float y, float z) => new Vector3(x, y, z - 46f);

        private void Bind(GameObject c)
        {
            _plate = c.transform.Find("Plate_5").GetComponent<PressurePlate>();
            _socket = c.transform.Find("Socket_5").GetComponent<LiquidSocket>();
            _lever = c.transform.Find("Lever_5").GetComponent<ReleaseLever>();
            _fan = c.transform.Find("Fan_5").GetComponent<DraftZone>();
            _shutter = c.transform.Find("Shutter_5").GetComponent<SlidingDoor>();
            _door = c.transform.Find("Door_5").GetComponent<SlidingDoor>();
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
            Assert.IsNotNull(prefab, "Chamber_05_Junction prefab missing; run Stateless/Build/Chamber 5");
            _room = TestRooms.CreateWithPrefabPlayer(40f);
            _chamber = Object.Instantiate(prefab, new Vector3(0f, 0f, -46f), Quaternion.identity, _room.Root.transform);

            // Stand-in for chamber 6: an empty instance and its checkpoint (index 5) just past the door.
            var next = Dummy("DummyChamber6", new Vector3(0f, 0f, -62f));
            var cp = new GameObject("Checkpoint") { layer = LayerMask.NameToLayer("Trigger") };
            cp.transform.SetParent(next.transform, false);
            cp.transform.localPosition = new Vector3(0f, 1.5f, -1.25f);
            var box = cp.AddComponent<BoxCollider>();
            box.isTrigger = true;
            box.size = new Vector3(4f, 3f, 1.5f);
            cp.AddComponent<Checkpoint>().ChamberIndex = 5;

            var go = new GameObject("Systems");
            go.SetActive(false);
            _mgr = go.AddComponent<ChamberManager>();
            var slots = new[]
            {
                new ChamberManager.Slot { prefab = null, instance = Dummy("DummyChamber1", Vector3.zero) },
                new ChamberManager.Slot { prefab = null, instance = Dummy("DummyChamber2", Vector3.zero) },
                new ChamberManager.Slot { prefab = null, instance = Dummy("DummyChamber3", Vector3.zero) },
                new ChamberManager.Slot { prefab = null, instance = Dummy("DummyChamber4", Vector3.zero) },
                new ChamberManager.Slot { prefab = prefab, instance = _chamber },
                new ChamberManager.Slot { prefab = null, instance = next },
            };
            typeof(ChamberManager).GetField("chambers", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(_mgr, slots);
            go.SetActive(true);
            _mgr.SetCurrent(4);

            Bind(_chamber);
            _bot = new PlayerBot(_room.Player);
            yield return null;
            _room.Motor.Teleport(_mgr.CurrentSpawnWorld);
            yield return new WaitForSeconds(0.4f);
        }

        // ---- solution fragments (PLAN 8.2) ----

        /// <summary>Switch with a short settle: right after Liquid coasts to a stop the fit check can graze the floor for a frame or two.</summary>
        private IEnumerator SwitchSettled(MatterState s)
        {
            float end = Time.time + 1f;
            while (_room.StateMachine.CurrentState != s && Time.time < end)
            {
                _room.StateMachine.TrySwitch(s);
                yield return new WaitForFixedUpdate();
            }
            Assert.AreEqual(s, _room.StateMachine.CurrentState, "Switch(" + s + ") refused at " + _room.Player.transform.position);
        }

        private IEnumerator Circuit()
        {
            yield return _bot.Switch(MatterState.Liquid);
            yield return _bot.MoveTo(W(-0.8f, 0f, -4.5f));   // the start crate (x -3.5..-1.5) blocks the straight line from the spawn
            yield return _bot.MoveTo(W(-3f, 0f, -4.5f));
            yield return _bot.MoveTo(W(-3f, 0f, -6.9f));
            yield return _bot.MoveTo(W(-4f, 0f, -7.9f));
            yield return _bot.WaitFor(() => _socket.IsActive, 3f, "Socket_5.IsActive");
            yield return _bot.Hold(new Vector2(0f, -1f), () => _room.StateMachine.CurrentState == MatterState.Gas, 3f);
            Assert.AreEqual(MatterState.Gas, _room.StateMachine.CurrentState, "wire did not force Gas");
            // Still touching the wire: back out as Gas first, or the wire converts Liquid straight back.
            yield return _bot.Hold(new Vector2(0f, 1f), () => _room.Player.transform.position.z > -46f - 8.6f, 3f);
            yield return _bot.Switch(MatterState.Liquid);
            yield return _bot.MoveTo(W(-3f, 0f, -7.2f));
            yield return _bot.MoveTo(W(-3f, 0f, -4.5f));
        }

        private IEnumerator LeverRoute()
        {
            yield return SwitchSettled(MatterState.Gas);
            yield return _bot.FlyTo(W(0.4f, 2.8f, -7.0f));
            yield return _bot.FlyTo(W(0.4f, 2.8f, -9.0f));
            yield return _bot.FlyTo(W(3.2f, 2.8f, -9.0f));
            yield return _bot.FlyTo(W(4f, 2.8f, -8f));
            yield return _bot.WaitFor(() => _lever.IsActive, 3f, "Lever_5.IsActive");
            yield return _bot.FlyTo(W(3.2f, 2.8f, -9.0f));
            yield return _bot.FlyTo(W(0.4f, 2.8f, -9.0f));
            yield return _bot.FlyTo(W(0f, 1.0f, -5f));
            yield return _bot.Switch(MatterState.Solid);
        }

        private IEnumerator CrateOn()
        {
            yield return _bot.Switch(MatterState.Solid);
            // The crate at its start (x -3.5..-1.5, z -4..-2) blocks the straight lines: go round its east end, along the south edge.
            yield return _bot.MoveTo(W(-0.7f, 0f, -4.5f));
            yield return _bot.MoveTo(W(-0.7f, 0f, -1.0f));
            yield return _bot.MoveTo(W(-4.7f, 0f, -1.0f));
            yield return _bot.MoveTo(W(-4.7f, 0f, -3.0f));
            yield return _bot.Hold(new Vector2(1f, 0f), () => _plate.IsActive, 6f);
            Assert.IsTrue(_plate.IsActive, "crate did not reach the plate");
        }

        private IEnumerator CrateOff()
        {
            // The heavy push (C04) stops the crate just past the plate edge, so it still blocks the middle of the room: go round its
            // south side (straight down from wherever the player stands, then east along z = -4.7), then push back west from the east face.
            yield return _bot.MoveTo(new Vector3(_room.Player.transform.position.x, 0f, W(0f, 0f, -4.7f).z));
            yield return _bot.MoveTo(W(4.6f, 0f, -4.7f));
            yield return _bot.MoveTo(W(4.6f, 0f, -3.0f));
            // Push all the way back to the rail start (the next CrateOn route assumes the crate is there).
            var crate = _plate.transform.parent.Find("Crate_5");   // not _chamber: a reset replaces the instance
            yield return _bot.Hold(new Vector2(-1f, 0f), () => crate.position.x < W(-2.4f, 0f, 0f).x, 12f);
            Assert.IsFalse(_plate.IsActive, "crate did not leave the plate");
        }

        private IEnumerator Exit()
        {
            yield return _bot.WaitFor(() => _door.Progress > 0.8f, 4f, "Door_5 Progress > 0.8");
            yield return _bot.MoveTo(W(-1.3f, 0f, -5f));
            yield return _bot.MoveTo(W(0f, 0f, -7f));
            yield return _bot.MoveTo(W(0f, 0f, -17.6f));
            Assert.AreEqual(5, _mgr.CurrentIndex, "sixth checkpoint not reached");
        }

        [UnityTest]
        public IEnumerator Chamber5_Solvable_LeverFirst()
        {
            yield return Setup();
            Assert.AreEqual(4, _mgr.CurrentIndex);
            Assert.IsFalse(_door.IsOpen);
            Assert.IsFalse(_fan.IsRunning, "fan should start stopped");
            Assert.IsFalse(_shutter.IsOpen);

            yield return Circuit();
            Assert.IsFalse(_fan.IsRunning);
            Assert.IsTrue(_shutter.IsOpen, "shutter closed after circuit");
            yield return LeverRoute();
            Assert.IsFalse(_door.IsOpen, "door open without the plate");
            yield return CrateOn();
            Assert.IsTrue(_fan.IsRunning, "fan should run with the plate held");
            yield return Exit();
        }

        [UnityTest]
        public IEnumerator Chamber5_Solvable_CrateFirst_ThenUndo()
        {
            yield return Setup();
            yield return CrateOn();
            Assert.IsTrue(_fan.IsRunning, "fan should run with the plate held");
            yield return Circuit();

            // The fan's draft pins Gas below the shutter.
            yield return SwitchSettled(MatterState.Gas);
            yield return _bot.FlyTo(W(0.4f, 2.8f, -9.0f), 0.5f, 4f, expectTimeout: true);
            Assert.Less(_room.Player.transform.position.y, 1.5f, "Gas rose against the fan");
            Assert.IsFalse(_lever.IsActive);
            // Pinned on the floor under the fan: Gas cannot crawl out (see report); shifting to Solid is the way out.
            yield return _bot.Switch(MatterState.Solid);
            yield return _bot.MoveTo(W(0f, 0f, -5f));

            yield return CrateOff();
            Assert.IsFalse(_fan.IsRunning, "fan still running with the plate empty");
            yield return LeverRoute();
            Assert.IsTrue(_lever.IsActive);
            yield return CrateOn();
            yield return Exit();
        }

        [UnityTest]
        public IEnumerator Chamber5_Loft_Sealed_Until_Circuit()
        {
            yield return Setup();
            Assert.IsFalse(_shutter.IsOpen);
            yield return SwitchSettled(MatterState.Gas);
            yield return _bot.FlyTo(W(0.4f, 2.8f, -7.0f));
            yield return _bot.FlyTo(W(3.2f, 2.8f, -9.0f), 0.5f, 5f, expectTimeout: true);
            Assert.Less(_room.Player.transform.position.x, 1.6f, "Gas entered the loft before the circuit");
            Assert.IsFalse(_lever.IsActive);

            // Gas also cannot use the circuit-room slot.
            yield return _bot.FlyTo(W(-3f, 0.5f, -4.5f));
            yield return _bot.FlyTo(W(-3f, 0.5f, -8f), 0.5f, 3f, expectTimeout: true);
            Assert.Greater(_room.Player.transform.position.z, -46f - 5.7f, "Gas got through the slot");
            Assert.IsFalse(_socket.IsActive);
        }

        [UnityTest]
        public IEnumerator Chamber5_BlastDoor_Needs_All_Three()
        {
            yield return Setup();

            // A: plate + lever, no circuit (lever reached by a set-up teleport; the loft is otherwise sealed).
            yield return SwitchSettled(MatterState.Gas);
            _room.Motor.Teleport(W(4f, 2.8f, -8f));
            yield return new WaitForSeconds(0.3f);
            yield return _bot.WaitFor(() => _lever.IsActive, 3f, "Lever_5.IsActive (teleported)");
            _room.Motor.Teleport(W(0f, 0.1f, -1.5f));
            yield return new WaitForSeconds(0.4f);
            yield return _bot.Switch(MatterState.Solid);
            yield return CrateOn();
            yield return new WaitForSeconds(1.5f);
            Assert.IsTrue(_plate.IsActive && _lever.IsActive && !_socket.IsActive);
            Assert.IsFalse(_door.IsOpen, "door opened with plate + lever only");
            Assert.Less(_door.Progress, 0.01f);

            // Fresh chamber for the circuit combinations.
            _mgr.ResetCurrentChamber();
            yield return null;
            yield return null;
            var slots = (ChamberManager.Slot[])typeof(ChamberManager).GetField("chambers", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(_mgr);
            Bind(slots[4].instance);
            yield return new WaitForSeconds(0.4f);
            Assert.IsFalse(_plate.IsActive || _lever.IsActive || _socket.IsActive, "reset left a source active");

            // B: plate + circuit, no lever.
            yield return CrateOn();
            yield return Circuit();
            yield return new WaitForSeconds(1.5f);
            Assert.IsTrue(_plate.IsActive && _socket.IsActive && !_lever.IsActive);
            Assert.IsFalse(_door.IsOpen, "door opened with plate + circuit only");

            // C: circuit + lever, plate released.
            yield return _bot.Switch(MatterState.Solid);
            yield return CrateOff();
            yield return LeverRoute();
            yield return new WaitForSeconds(1.5f);
            Assert.IsTrue(_socket.IsActive && _lever.IsActive && !_plate.IsActive);
            Assert.IsFalse(_door.IsOpen, "door opened with circuit + lever only");

            // Control: the third condition opens it.
            yield return CrateOn();
            yield return _bot.WaitFor(() => _door.IsOpen, 3f, "Door_5.IsOpen with all three");
        }

        [UnityTest, Explicit("Screenshots only")]
        public IEnumerator Capture_T26()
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
            cam.transform.position = new Vector3(0f, 30f, -8f);
            cam.transform.rotation = Quaternion.Euler(90f, 180f, 0f);
            Shot(cam, "T26_c5_top");

            // Gameplay-style camera in the yard, looking north at the circuit room, corridor and loft.
            pl.GetComponent<PlayerMotor>().Teleport(new Vector3(0f, 0.1f, -3.5f));
            yield return new WaitForSeconds(1.0f);
            yield return new WaitForEndOfFrame();
            var p = pl.transform.position;
            cam.fieldOfView = 48f;
            cam.transform.position = p + new Vector3(0f, 8.3f, 7.6f);
            cam.transform.rotation = Quaternion.LookRotation(p + new Vector3(0f, 0.9f, -0.6f) - cam.transform.position);
            Shot(cam, "T26_c5_game");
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
