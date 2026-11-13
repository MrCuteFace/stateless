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
    /// <summary>T21: the real Assets/Prefabs/Puzzle prefabs wired together on a flat room and driven by PlayerBot.</summary>
    public class PuzzleElementTests
    {
        private TestRoom _room;
        private PlayerBot _bot;

        [TearDown]
        public void TearDown()
        {
            if (_room != null) _room.Destroy();
            _room = null;
        }

        private IEnumerator Setup()
        {
            _room = TestRooms.CreateWithPrefabPlayer(30f);
            _bot = new PlayerBot(_room.Player);
            yield return new WaitForSeconds(0.3f);
        }

        private static void SetField(object target, string name, object value)
        {
            var f = target.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
            Assert.IsNotNull(f, "field " + name + " missing on " + target.GetType().Name);
            f.SetValue(target, value);
        }

        /// <summary>Instantiates a real puzzle prefab; Awake is deferred until configure has run.</summary>
        private T Spawn<T>(string prefabName, Vector3 pos, float yaw = 0f, Action<T> configure = null) where T : Component
        {
            var prefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Puzzle/" + prefabName + ".prefab");
            Assert.IsNotNull(prefab, prefabName + " prefab missing");
            var holder = new GameObject("Holder_" + prefabName);
            holder.SetActive(false);
            var go = UnityEngine.Object.Instantiate(prefab, holder.transform);
            go.transform.SetPositionAndRotation(pos, Quaternion.Euler(0f, yaw, 0f));
            var comp = go.GetComponent<T>();
            Assert.IsNotNull(comp, prefabName + " has no " + typeof(T).Name);
            configure?.Invoke(comp);
            holder.SetActive(true);
            go.transform.SetParent(_room.Root.transform, true);
            UnityEngine.Object.Destroy(holder);
            return comp;
        }

        private SignalGate MakeGate(SignalGate.Mode mode, SignalSource[] sources, SlidingDoor door, params MonoBehaviour[] consumers)
        {
            var go = new GameObject("Gate");
            go.SetActive(false);
            go.transform.SetParent(_room.Root.transform, false);
            var g = go.AddComponent<SignalGate>();
            SetField(g, "sources", sources);
            SetField(g, "mode", mode);
            SetField(g, "door", door);
            SetField(g, "consumers", consumers);
            go.SetActive(true);
            return g;
        }

        private GameObject Slab(string name, Vector3 centre, Vector3 size, bool visible = true)
        {
            var s = TestRooms.CreateSlab(_room, centre, size);
            s.name = name;
            if (!visible) UnityEngine.Object.Destroy(s.GetComponent<MeshRenderer>());
            return s;
        }

        [UnityTest]
        public IEnumerator Plate_Crate_Gate_Opens_And_Closes_Blast_Door()
        {
            yield return Setup();
            var plate = Spawn<PressurePlate>("PressurePlate", new Vector3(0f, 0f, -6f));
            var crate = Spawn<CrateRail>("Crate_Rail", new Vector3(3f, 0.98f, -6f), 0f, r =>
            {
                SetField(r, "worldAxis", Vector3.right);
                SetField(r, "minOffset", -9f);
                SetField(r, "maxOffset", 1f);
            });
            var door = Spawn<SlidingDoor>("BlastDoor", new Vector3(0f, 1.5f, -12f));
            MakeGate(SignalGate.Mode.All, new SignalSource[] { plate }, door);

            _room.Motor.Teleport(new Vector3(6f, 0.05f, -6f));
            yield return new WaitForSeconds(0.3f);
            Assert.IsFalse(plate.IsActive);
            Assert.IsFalse(door.IsOpen);

            // Push the crate west onto the plate.
            yield return _bot.Hold(new Vector2(-1f, 0f), () => plate.IsActive, 8f);
            Assert.IsTrue(plate.IsActive, "crate did not press the plate");
            yield return _bot.WaitFor(() => door.IsOpen, 2f, "door IsOpen");
            yield return _bot.WaitFor(() => door.Progress > 0.8f, 3f, "door Progress > 0.8");

            // Keep pushing until the crate (and the player behind it) is clear of the plate.
            yield return _bot.Hold(new Vector2(-1f, 0f), () => crate.transform.position.x < -4.5f, 8f);
            yield return _bot.WaitFor(() => !plate.IsActive, 2f, "plate released");
            yield return _bot.WaitFor(() => !door.IsOpen, 2f, "door closed again");
            Assert.IsFalse(door.IsOpen);
        }

        [UnityTest]
        public IEnumerator Liquid_Socket_Latches()
        {
            yield return Setup();
            var socket = Spawn<LiquidSocket>("LiquidSocket", new Vector3(0f, 0f, -6f));
            _room.Motor.Teleport(new Vector3(4f, 0.05f, -6f));
            yield return _bot.Switch(MatterState.Liquid);
            Assert.IsFalse(socket.IsActive);

            yield return _bot.MoveTo(new Vector3(0f, 0f, -6f), 0.4f);
            yield return _bot.WaitFor(() => socket.IsActive, 2f, "socket active");

            // Leave as Solid; a latching socket must stay on.
            yield return _bot.Switch(MatterState.Solid);
            yield return _bot.MoveTo(new Vector3(6f, 0f, -6f));
            yield return new WaitForSeconds(0.4f);
            Assert.IsTrue(socket.IsActive, "socket unlatched after the player left");
        }

        [UnityTest]
        public IEnumerator Fuse_Pickup_Socket_Insert_Powers_Signal()
        {
            yield return Setup();
            var fuse = Spawn<Carryable>("Fuse", new Vector3(4f, 0.3f, -6f));
            var socket = Spawn<DoorSocket>("FuseSocket", new Vector3(-4f, 0f, -6f), 0f);
            var door = Spawn<SlidingDoor>("VentShutter", new Vector3(-4f, 3.2f, -10f));
            MakeGate(SignalGate.Mode.All, new SignalSource[] { socket }, door);
            var carry = _room.Player.GetComponent<PlayerCarry>();
            Assert.IsNotNull(carry);

            _room.Motor.Teleport(new Vector3(5f, 0.05f, -6f));
            yield return new WaitForSeconds(0.6f);
            Assert.IsFalse(socket.IsActive);
            Assert.IsTrue(carry.TryPickup(), "could not pick up the fuse");
            Assert.IsTrue(carry.IsHolding);

            yield return _bot.MoveTo(new Vector3(-4f, 0f, -6.2f), 0.4f);
            Assert.IsTrue(carry.TryApply(), "fuse not accepted by the socket");
            Assert.IsTrue(socket.IsFilled);
            Assert.IsTrue(socket.IsActive, "socket signal not on");
            Assert.IsFalse(carry.IsHolding);
            yield return _bot.WaitFor(() => door.IsOpen, 1f, "gate opened the shutter");
        }

        [UnityTest]
        public IEnumerator Lever_Latches_When_Touched_As_Gas()
        {
            yield return Setup();
            var lever = Spawn<ReleaseLever>("Lever", new Vector3(0f, 0f, -6f));
            _room.Motor.Teleport(new Vector3(5f, 0.05f, -6f));
            yield return _bot.Switch(MatterState.Gas);
            Assert.IsFalse(lever.IsActive);
            yield return _bot.FlyTo(new Vector3(0f, 1.0f, -6f), 0.5f);
            yield return _bot.WaitFor(() => lever.IsActive, 2f, "lever active");

            yield return _bot.FlyTo(new Vector3(6f, 1.0f, -6f), 0.5f);
            yield return new WaitForSeconds(0.3f);
            Assert.IsTrue(lever.IsActive, "lever unlatched");
        }

        [UnityTest]
        public IEnumerator Fan_And_Cooler_Column_Condenses_Gas()
        {
            yield return Setup();
            Slab("Ceiling", new Vector3(0f, 4.25f, 0f), new Vector3(30f, 0.5f, 30f), false);
            var fan = Spawn<DraftZone>("CeilingFan", new Vector3(0f, 4f, -6f));
            var cooler = Spawn<HazardZone>("CoolingGrate", new Vector3(0f, 0f, -6f));
            bool converted = false;
            cooler.Converted += (a, b) => converted = a == MatterState.Gas && b == MatterState.Liquid;
            Assert.IsTrue(fan.IsRunning);

            _room.StateMachine.ForceSwitch(MatterState.Gas);
            _room.Motor.Teleport(new Vector3(0f, 3.1f, -6f));
            yield return new WaitForSeconds(0.05f);
            Assert.AreEqual(MatterState.Gas, _room.StateMachine.CurrentState);
            yield return _bot.WaitFor(() => _room.StateMachine.CurrentState == MatterState.Liquid, 3f, "gas condensed to liquid");
            Assert.IsTrue(converted, "cooler did not report Gas -> Liquid");
        }

        [UnityTest]
        public IEnumerator Heater_Toggled_By_Lever_Through_Gate()
        {
            yield return Setup();
            var heater = Spawn<HazardZone>("HeaterCoil", new Vector3(0f, 0f, -6f));
            var lever = Spawn<ReleaseLever>("Lever", new Vector3(6f, 0f, -6f));
            // Lever on -> heater off (invertPower), exactly as chamber 4 uses it.
            SetField(heater, "invertPower", true);
            MakeGate(SignalGate.Mode.All, new SignalSource[] { lever }, null, heater);
            Assert.IsTrue(heater.IsActive);

            // Heater live: Liquid is turned into Gas.
            _room.StateMachine.ForceSwitch(MatterState.Liquid);
            _room.Motor.Teleport(new Vector3(0f, 0.05f, -6f));
            yield return new WaitForSeconds(0.5f);
            Assert.AreEqual(MatterState.Gas, _room.StateMachine.CurrentState, "live heater did not vaporise Liquid");

            // Gas pulls the lever.
            yield return _bot.FlyTo(new Vector3(6f, 1.0f, -6f), 0.5f);
            yield return _bot.WaitFor(() => lever.IsActive, 2f, "lever active");
            Assert.IsFalse(heater.IsActive, "gate did not switch the heater off");

            // Heater dead: Liquid passes through unchanged and Solid is not killed.
            _room.StateMachine.ForceSwitch(MatterState.Liquid);
            _room.Motor.Teleport(new Vector3(0f, 0.05f, -6f));
            yield return new WaitForSeconds(0.5f);
            Assert.AreEqual(MatterState.Liquid, _room.StateMachine.CurrentState, "dead heater still converted Liquid");
            _room.StateMachine.ForceSwitch(MatterState.Solid);
            yield return new WaitForSeconds(0.5f);
            Assert.IsFalse(_room.Player.GetComponent<PlayerRespawn>().IsDying, "dead heater killed Solid");
        }

        [UnityTest]
        public IEnumerator Vent_Shutter_Opens_From_Gate_And_Lets_Gas_Through()
        {
            yield return Setup();
            // Wall at z = -10 with a 1.6 x 1.2 vent at y 2.6..3.8 (x = 0), closed by the shutter.
            Slab("WallLow", new Vector3(0f, 1.275f, -10f), new Vector3(30f, 2.55f, 0.5f));
            Slab("WallHigh", new Vector3(0f, 3.925f, -10f), new Vector3(30f, 0.15f, 0.5f));
            Slab("WallL", new Vector3(8.675f, 3.2f, -10f), new Vector3(15.65f - 0.0f, 1.3f, 0.5f));
            Slab("WallR", new Vector3(-8.675f, 3.2f, -10f), new Vector3(15.65f, 1.3f, 0.5f));
            Slab("Ceiling", new Vector3(0f, 4.25f, -10f), new Vector3(30f, 0.5f, 30f), false);
            var shutter = Spawn<SlidingDoor>("VentShutter", new Vector3(0f, 3.2f, -10f));
            var lever = Spawn<ReleaseLever>("Lever", new Vector3(5f, 0f, -5f));
            MakeGate(SignalGate.Mode.All, new SignalSource[] { lever }, shutter);

            _room.StateMachine.ForceSwitch(MatterState.Gas);
            _room.Motor.Teleport(new Vector3(0f, 2.8f, -7f));
            yield return new WaitForSeconds(0.1f);

            // Shut: Gas cannot reach the far side.
            yield return _bot.FlyTo(new Vector3(0f, 2.8f, -12f), 0.5f, 3f, expectTimeout: true);
            Assert.IsTrue(_bot.LastStepTimedOut);
            Assert.Greater(_room.Player.transform.position.z, -10f, "gas passed a closed shutter");
            Assert.IsFalse(shutter.IsOpen);

            // Lever -> gate -> shutter opens.
            yield return _bot.FlyTo(new Vector3(5f, 1.0f, -5f), 0.5f);
            yield return _bot.WaitFor(() => lever.IsActive, 2f, "lever active");
            yield return _bot.WaitFor(() => shutter.IsOpen, 1f, "shutter IsOpen");
            yield return _bot.WaitFor(() => shutter.Progress > 0.95f, 2f, "shutter fully open");

            yield return _bot.FlyTo(new Vector3(0f, 2.8f, -7f), 0.5f);
            yield return _bot.FlyTo(new Vector3(0f, 2.8f, -12f), 0.5f, 6f);
            Assert.Less(_room.Player.transform.position.z, -10.5f, "gas did not get through the open vent");
        }
    
        [UnityTest, Explicit("Screenshot only")]
        public IEnumerator Capture_T21_Bench()
        {
            yield return UnityEditor.SceneManagement.EditorSceneManager.LoadSceneAsyncInPlayMode("Assets/Scenes/LookDev.unity",
                new UnityEngine.SceneManagement.LoadSceneParameters(UnityEngine.SceneManagement.LoadSceneMode.Single));
            yield return null;
            var cam = Camera.main;
            var dv = GameObject.Find("Divider"); if (dv != null) UnityEngine.Object.Destroy(dv);
            var sh = GameObject.Find("Shell_Root");
            if (sh != null) foreach (var r in sh.GetComponentsInChildren<Renderer>()) if (r.bounds.center.z > -0.8f) r.enabled = false;
            _room = new TestRoom { Root = new GameObject("Bench") };
            string[] names = { "PressurePlate", "Crate_Rail", "LiquidSocket", "Fuse", "FuseSocket", "Lever", "HeaterCoil", "CoolingGrate", "LiveWire", "FloorDrain", "BlastDoor", "VentShutter", "IndicatorLamp" };
            var bf = GameObject.CreatePrimitive(PrimitiveType.Cube); bf.transform.SetParent(_room.Root.transform);
            bf.transform.position = new Vector3(-1.5f, -0.25f, 30f); bf.transform.localScale = new Vector3(44f, 0.5f, 8f);
            var bm = UnityEditor.AssetDatabase.LoadAssetAtPath<Material>("Assets/Art/Materials/M_Floor.mat"); if (bm != null) bf.GetComponent<Renderer>().sharedMaterial = bm;
            float x = 18f;
            foreach (var n in names)
            {
                var prefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Puzzle/" + n + ".prefab");
                float y = n == "Crate_Rail" ? 0.98f : n == "BlastDoor" ? 1.5f : n == "VentShutter" ? 1.8f : n == "Fuse" ? 0.3f : 0f;
                var go = UnityEngine.Object.Instantiate(prefab, new Vector3(x, y, 30f), Quaternion.identity, _room.Root.transform);
                x -= 3.0f;
            }
            var fan = UnityEngine.Object.Instantiate(UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Puzzle/CeilingFan.prefab"),
                new Vector3(x, 4f, 30f), Quaternion.identity, _room.Root.transform);
            yield return new WaitForSeconds(1.5f);
            yield return new WaitForEndOfFrame();
            float cx = 18f + (x - 18f) / 2f;
            cam.transform.position = new Vector3(cx, 6f, 66f);
            cam.transform.rotation = Quaternion.LookRotation(new Vector3(cx, 2.2f, 30f) - cam.transform.position);
            cam.fieldOfView = 50f;
            var rt = new RenderTexture(1920, 1080, 24, RenderTextureFormat.ARGB32);
            cam.targetTexture = rt; cam.Render();
            RenderTexture.active = rt;
            var tex = new Texture2D(1920, 1080, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, 1920, 1080), 0, 0); tex.Apply();
            RenderTexture.active = null; cam.targetTexture = null;
            System.IO.Directory.CreateDirectory("Screenshots/WingA");
            System.IO.File.WriteAllBytes("Screenshots/WingA/T21_bench.png", tex.EncodeToPNG());
        }
}
}
