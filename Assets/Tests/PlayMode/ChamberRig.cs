using System;
using System.Collections;
using System.Reflection;
using NUnit.Framework;
using Stateless.Player;
using Stateless.World;
using UnityEditor;
using UnityEngine;

namespace Stateless.Tests
{
    /// <summary>
    /// Shared T35 harness. A rig is either (a) one real chamber prefab in a flat test room with dummy neighbours
    /// (Create) or (b) the real Wing_A scene (FromScene). Both expose the same bot/manager so the per-chamber
    /// solution scripts in <see cref="Routes"/> (PLAN 8.2) run unchanged in the full playthrough and in the negative tests.
    /// </summary>
    public sealed class ChamberRig
    {
        public static readonly float[] ChamberZ = { 0f, -10f, -22f, -34f, -46f, -62f };
        private static readonly string[] Paths =
        {
            "Chamber_01_Intake", "Chamber_02_Seepage", "Chamber_03_Updraft",
            "Chamber_04_Relay", "Chamber_05_Junction", "Chamber_06_Exit",
        };
        private static readonly FieldInfo SlotsField = typeof(ChamberManager).GetField("chambers", BindingFlags.Instance | BindingFlags.NonPublic);

        public TestRoom Room;                 // null for the real scene
        public GameObject Player;
        public PlayerStateMachine SM;
        public PlayerMotor Motor;
        public PlayerCarry Carry;
        public PlayerBot Bot;
        public ChamberManager Mgr;
        private int _realIndex = -1;
        private GameObject _realOriginal;

        public ChamberManager.Slot[] Slots => (ChamberManager.Slot[])SlotsField.GetValue(Mgr);
        public Transform Ch(int i) => Slots[i].instance.transform;
        public Vector3 W(int ch, float x, float y, float z) => new Vector3(x, y, z + ChamberZ[ch]);
        public T Get<T>(int ch, string name) where T : Component
        {
            var t = Ch(ch).Find(name);
            Assert.IsNotNull(t, "chamber " + (ch + 1) + " has no child '" + name + "'");
            return t.GetComponent<T>();
        }

        private void Wire(GameObject player)
        {
            Player = player;
            SM = player.GetComponent<PlayerStateMachine>();
            Motor = player.GetComponent<PlayerMotor>();
            Carry = player.GetComponent<PlayerCarry>();
            Bot = new PlayerBot(player);
        }

        /// <summary>The loaded Wing_A scene as-is (no teleports, nothing created).</summary>
        public static ChamberRig FromScene()
        {
            var r = new ChamberRig { Mgr = ChamberManager.Instance };
            Assert.IsNotNull(r.Mgr, "ChamberManager missing from scene");
            var sm = UnityEngine.Object.FindFirstObjectByType<PlayerStateMachine>();
            Assert.IsNotNull(sm, "Player missing from scene");
            r.Wire(sm.gameObject);
            return r;
        }

        /// <summary>One real chamber (index 0..4) at its Wing_A position, dummy neighbours, player at its spawn.</summary>
        public static IEnumerator Create(int index, Action<ChamberRig> done)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Chambers/" + Paths[index] + ".prefab");
            Assert.IsNotNull(prefab, Paths[index] + " prefab missing");
            var r = new ChamberRig();
            r.Room = TestRooms.CreateWithPrefabPlayer(40f);
            var chamber = UnityEngine.Object.Instantiate(prefab, new Vector3(0f, 0f, ChamberZ[index]), Quaternion.identity, r.Room.Root.transform);

            GameObject Dummy(string n, Vector3 pos)
            {
                var g = new GameObject(n);
                g.transform.SetParent(r.Room.Root.transform, false);
                g.transform.position = pos;
                return g;
            }

            // Stand-in for the next chamber: empty instance + checkpoint just past the door.
            var next = Dummy("DummyNext", new Vector3(0f, 0f, ChamberZ[index + 1]));
            var cp = new GameObject("Checkpoint") { layer = LayerMask.NameToLayer("Trigger") };
            cp.transform.SetParent(next.transform, false);
            cp.transform.localPosition = new Vector3(0f, 1.5f, -1.25f);
            var box = cp.AddComponent<BoxCollider>();
            box.isTrigger = true;
            box.size = new Vector3(4f, 3f, 1.5f);
            cp.AddComponent<Checkpoint>().ChamberIndex = index + 1;

            var go = new GameObject("Systems");
            go.SetActive(false);
            r.Mgr = go.AddComponent<ChamberManager>();
            var slots = new ChamberManager.Slot[index + 2];
            for (int i = 0; i < index; i++) slots[i] = new ChamberManager.Slot { instance = Dummy("Dummy" + i, Vector3.zero) };
            slots[index] = new ChamberManager.Slot { prefab = prefab, instance = chamber };
            slots[index + 1] = new ChamberManager.Slot { instance = next };
            SlotsField.SetValue(r.Mgr, slots);
            go.SetActive(true);
            r.Mgr.SetCurrent(index);
            r._realIndex = index;
            r._realOriginal = chamber;

            r.Wire(r.Room.Player);
            yield return null;
            r.Motor.Teleport(r.Mgr.CurrentSpawnWorld);
            yield return new WaitForSeconds(0.4f);
            done(r);
        }

        /// <summary>Destroy everything the rig made (including the instance ResetCurrentChamber created at scene root).</summary>
        public void Cleanup()
        {
            if (Room == null) return;
            if (Mgr != null && _realIndex >= 0)
            {
                var s = Slots;
                if (s != null && s[_realIndex].instance != null && s[_realIndex].instance != _realOriginal)
                    UnityEngine.Object.DestroyImmediate(s[_realIndex].instance);
            }
            Room.Destroy();
            Room = null;
        }

        /// <summary>Switch with a short settle: right after Liquid coasts to a stop the fit check can graze the floor for a frame or two.</summary>
        public IEnumerator SwitchSettled(MatterState s)
        {
            float end = Time.time + 1f;
            while (SM.CurrentState != s && Time.time < end)
            {
                SM.TrySwitch(s);
                yield return new WaitForFixedUpdate();
            }
            Assert.AreEqual(s, SM.CurrentState, "Switch(" + s + ") refused at " + Player.transform.position);
        }
    }

    /// <summary>Per-chamber solution scripts (PLAN 8.2, with the deviations the T22-T26 bot tests found).</summary>
    public static class Routes
    {
        // ---------------- Chamber 1 ----------------
        public static IEnumerator C1(ChamberRig r)
        {
            var plate = r.Get<PressurePlate>(0, "Plate_1");
            var door = r.Get<SlidingDoor>(0, "Door_1");
            var b = r.Bot;
            yield return b.MoveTo(r.W(0, 5.0f, 0f, -2.0f));
            yield return b.MoveTo(r.W(0, 5.0f, 0f, -4.0f));
            yield return b.Hold(new Vector2(-1f, 0f), () => plate.IsActive, 8f);
            Assert.IsTrue(plate.IsActive, "crate did not press Plate_1");
            yield return b.WaitFor(() => door.Progress > 0.8f, 4f, "Door_1 Progress > 0.8");
            yield return b.MoveTo(r.W(0, 0f, 0f, -8.5f));
            yield return b.MoveTo(r.W(0, 0f, 0f, -11.6f));
            Assert.AreEqual(1, r.Mgr.CurrentIndex, "second checkpoint not reached");
        }

        // ---------------- Chamber 2 (route B) ----------------
        public static IEnumerator C2(ChamberRig r)
        {
            var socket = r.Get<LiquidSocket>(1, "Socket_2");
            var door = r.Get<SlidingDoor>(1, "Door_2");
            var b = r.Bot;
            yield return b.Switch(MatterState.Liquid);
            yield return b.MoveTo(r.W(1, 3f, 0f, -4.5f));
            yield return b.MoveTo(r.W(1, 3f, 0f, -7.4f));
            yield return b.Switch(MatterState.Solid);
            yield return b.MoveTo(r.W(1, -2.5f, 0f, -8f));
            yield return b.MoveTo(r.W(1, -4f, 0f, -8f));
            yield return b.Switch(MatterState.Liquid);
            yield return b.WaitFor(() => socket.IsActive, 2f, "Socket_2.IsActive");
            yield return b.Switch(MatterState.Solid);
            yield return b.WaitFor(() => door.Progress > 0.8f, 4f, "Door_2 Progress > 0.8");
            yield return b.MoveTo(r.W(1, -1.5f, 0f, -11f));
            yield return b.MoveTo(r.W(1, 0f, 0f, -11.2f));
            yield return b.MoveTo(r.W(1, 0f, 0f, -13.6f));
            Assert.AreEqual(2, r.Mgr.CurrentIndex, "third checkpoint not reached");
        }

        // ---------------- Chamber 3 ----------------
        public static IEnumerator C3(ChamberRig r)
        {
            var lever = r.Get<ReleaseLever>(2, "Lever_3");
            var door = r.Get<SlidingDoor>(2, "Door_3");
            var b = r.Bot;
            yield return b.Switch(MatterState.Gas);
            yield return b.FlyTo(r.W(2, 1f, 2.8f, -3.5f));
            yield return b.FlyTo(r.W(2, 1f, 2.8f, -5.7f));
            yield return b.FlyTo(r.W(2, -0.5f, 2.9f, -10.75f));
            yield return b.FlyTo(r.W(2, 3.6f, 2.9f, -10.75f));
            yield return b.WaitFor(() => lever.IsActive, 3f, "Lever_3.IsActive");
            yield return b.FlyTo(r.W(2, 0f, 1.0f, -10.6f));
            yield return b.Switch(MatterState.Solid);
            yield return b.WaitFor(() => door.Progress > 0.8f, 4f, "Door_3 Progress > 0.8");
            yield return b.MoveTo(r.W(2, 0f, 0f, -13.6f));
            Assert.AreEqual(3, r.Mgr.CurrentIndex, "fourth checkpoint not reached");
        }

        // ---------------- Chamber 4 ----------------
        public static IEnumerator C4GasToLever(ChamberRig r)
        {
            var lever = r.Get<ReleaseLever>(3, "Lever_4");
            var heater = r.Get<HazardZone>(3, "Heater_4");
            var b = r.Bot;
            yield return b.Switch(MatterState.Gas);
            yield return b.FlyTo(r.W(3, -3f, 2.8f, -6.5f));
            yield return b.FlyTo(r.W(3, -3f, 2.8f, -9.0f));
            yield return b.FlyTo(r.W(3, -4.5f, 1.2f, -10.8f));
            yield return b.WaitFor(() => lever.IsActive && !heater.IsActive, 3f, "Lever_4.IsActive && !Heater_4.IsActive");
        }

        public static IEnumerator C4(ChamberRig r)
        {
            var door = r.Get<SlidingDoor>(3, "Door_4");
            var b = r.Bot;
            yield return C4GasToLever(r);
            yield return b.FlyTo(r.W(3, -4.6f, 0.7f, -9.4f));
            yield return b.Switch(MatterState.Solid);
            yield return b.MoveTo(r.W(3, -4.5f, 0f, -9.6f));
            Assert.IsTrue(r.Carry.TryPickup(), "fuse pickup failed");
            yield return b.Switch(MatterState.Liquid);
            Assert.IsTrue(r.Carry.IsHolding, "Liquid dropped the fuse");
            yield return b.MoveTo(r.W(3, -5f, 0f, -9f));
            yield return b.MoveTo(r.W(3, -5f, 0f, -6.4f));
            yield return b.MoveTo(r.W(3, -5f, 0f, -4.5f));
            Assert.IsTrue(r.Carry.IsHolding, "fuse lost on the way out");
            yield return b.Switch(MatterState.Solid);
            yield return b.MoveTo(r.W(3, 3f, 0f, -10.5f));
            Assert.IsTrue(r.Carry.TryApply(), "fuse not accepted");
            yield return b.WaitFor(() => door.Progress > 0.8f, 4f, "Door_4 Progress > 0.8");
            yield return b.MoveTo(r.W(3, 0f, 0f, -10.5f));
            yield return b.MoveTo(r.W(3, 0f, 0f, -13.6f));
            Assert.AreEqual(4, r.Mgr.CurrentIndex, "fifth checkpoint not reached");
        }

        // ---------------- Chamber 5 fragments ----------------
        public static IEnumerator C5Circuit(ChamberRig r)
        {
            var socket = r.Get<LiquidSocket>(4, "Socket_5");
            var b = r.Bot;
            float z0 = ChamberRig.ChamberZ[4];
            yield return b.Switch(MatterState.Liquid);
            yield return b.MoveTo(r.W(4, -0.8f, 0f, -4.5f));   // the start crate (x -3.5..-1.5) blocks the straight line from the spawn
            yield return b.MoveTo(r.W(4, -3f, 0f, -4.5f));
            yield return b.MoveTo(r.W(4, -3f, 0f, -6.9f));
            yield return b.MoveTo(r.W(4, -4f, 0f, -7.9f));
            yield return b.WaitFor(() => socket.IsActive, 3f, "Socket_5.IsActive");
            yield return b.Hold(new Vector2(0f, -1f), () => r.SM.CurrentState == MatterState.Gas, 3f);
            Assert.AreEqual(MatterState.Gas, r.SM.CurrentState, "wire did not force Gas");
            // Still touching the wire: back out as Gas first, or the wire converts Liquid straight back.
            yield return b.Hold(new Vector2(0f, 1f), () => r.Player.transform.position.z > z0 - 8.6f, 3f);
            yield return b.Switch(MatterState.Liquid);
            yield return b.MoveTo(r.W(4, -3f, 0f, -7.2f));
            yield return b.MoveTo(r.W(4, -3f, 0f, -4.5f));
        }

        public static IEnumerator C5LeverRoute(ChamberRig r)
        {
            var lever = r.Get<ReleaseLever>(4, "Lever_5");
            var b = r.Bot;
            yield return r.SwitchSettled(MatterState.Gas);
            yield return b.FlyTo(r.W(4, 0.4f, 2.8f, -7.0f));
            yield return b.FlyTo(r.W(4, 0.4f, 2.8f, -9.0f));
            yield return b.FlyTo(r.W(4, 3.2f, 2.8f, -9.0f));
            yield return b.FlyTo(r.W(4, 4f, 2.8f, -8f));
            yield return b.WaitFor(() => lever.IsActive, 3f, "Lever_5.IsActive");
            yield return b.FlyTo(r.W(4, 3.2f, 2.8f, -9.0f));
            yield return b.FlyTo(r.W(4, 0.4f, 2.8f, -9.0f));
            yield return b.FlyTo(r.W(4, 0f, 1.0f, -5f));
            yield return b.Switch(MatterState.Solid);
        }

        public static IEnumerator C5CrateOn(ChamberRig r)
        {
            var plate = r.Get<PressurePlate>(4, "Plate_5");
            var b = r.Bot;
            yield return b.Switch(MatterState.Solid);
            // The crate at its start (x -3.5..-1.5, z -4..-2) blocks the straight lines: go round its east end, along the south edge.
            yield return b.MoveTo(r.W(4, -0.7f, 0f, -4.5f));
            yield return b.MoveTo(r.W(4, -0.7f, 0f, -1.0f));
            yield return b.MoveTo(r.W(4, -4.7f, 0f, -1.0f));
            yield return b.MoveTo(r.W(4, -4.7f, 0f, -3.0f));
            yield return b.Hold(new Vector2(1f, 0f), () => plate.IsActive, 6f);
            Assert.IsTrue(plate.IsActive, "crate did not reach Plate_5");
        }

        public static IEnumerator C5CrateOff(ChamberRig r)
        {
            var plate = r.Get<PressurePlate>(4, "Plate_5");
            var b = r.Bot;
            // The heavy push (C04) stops the crate just past the plate edge, so it still blocks the middle of the room: go round its
            // south side (straight down from wherever the player stands, then east along z = -4.7), then push back west from the east face.
            yield return b.MoveTo(new Vector3(r.Player.transform.position.x, 0f, r.W(4, 0f, 0f, -4.7f).z));
            yield return b.MoveTo(r.W(4, 4.6f, 0f, -4.7f));
            yield return b.MoveTo(r.W(4, 4.6f, 0f, -3.0f));
            // Push all the way back to the rail start (the next C5CrateOn route assumes the crate is there).
            var crate = r.Get<CrateRail>(4, "Crate_5").transform;
            yield return b.Hold(new Vector2(-1f, 0f), () => crate.position.x < r.W(4, -2.4f, 0f, 0f).x, 12f);
            Assert.IsFalse(plate.IsActive, "crate did not leave Plate_5");
        }

        public static IEnumerator C5Exit(ChamberRig r)
        {
            var door = r.Get<SlidingDoor>(4, "Door_5");
            var b = r.Bot;
            yield return b.WaitFor(() => door.Progress > 0.8f, 4f, "Door_5 Progress > 0.8");
            yield return b.MoveTo(r.W(4, -1.3f, 0f, -5f));
            yield return b.MoveTo(r.W(4, 0f, 0f, -7f));
            yield return b.MoveTo(r.W(4, 0f, 0f, -17.6f));
            Assert.AreEqual(5, r.Mgr.CurrentIndex, "sixth checkpoint not reached");
        }

        /// <summary>Chamber 5, lever first (PLAN 8.2).</summary>
        public static IEnumerator C5(ChamberRig r)
        {
            var fan = r.Get<DraftZone>(4, "Fan_5");
            var shutter = r.Get<SlidingDoor>(4, "Shutter_5");
            var door = r.Get<SlidingDoor>(4, "Door_5");
            yield return C5Circuit(r);
            Assert.IsFalse(fan.IsRunning, "fan running after circuit alone");
            Assert.IsTrue(shutter.IsOpen, "shutter closed after circuit");
            yield return C5LeverRoute(r);
            Assert.IsFalse(door.IsOpen, "Door_5 open without the plate");
            yield return C5CrateOn(r);
            Assert.IsTrue(fan.IsRunning, "fan should run with the plate held");
            yield return C5Exit(r);
        }

        /// <summary>After C5: walk into the exit corridor and on to the LevelExit trigger.</summary>
        public static IEnumerator ToLevelExit(ChamberRig r)
        {
            yield return r.Bot.MoveTo(r.W(4, 0f, 0f, -19.0f));
        }
    }
}
