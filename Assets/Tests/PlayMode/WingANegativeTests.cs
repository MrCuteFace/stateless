using System.Collections;
using System.Linq;
using NUnit.Framework;
using Stateless.Player;
using Stateless.World;
using UnityEngine;
using UnityEngine.TestTools;

namespace Stateless.Tests
{
    /// <summary>T35 / PLAN 8.4: the puzzles cannot be skipped. Each test builds one real chamber in a test room (ChamberRig).</summary>
    public class WingANegativeTests
    {
        private ChamberRig _rig;

        [TearDown]
        public void TearDown()
        {
            if (_rig != null) _rig.Cleanup();
            _rig = null;
        }

        private IEnumerator Rig(int index)
        {
            yield return ChamberRig.Create(index, r => _rig = r);
        }

        private IEnumerator Settle(float seconds = 0.4f) { yield return new WaitForSeconds(seconds); }

        // ---------------- Chamber 1 ----------------

        [UnityTest]
        public IEnumerator C1_Gas_And_Liquid_Cannot_Press_Plate()
        {
            yield return Rig(0);
            var plate = _rig.Get<PressurePlate>(0, "Plate_1");
            Vector3 onPlate = plate.transform.position + Vector3.up * 0.1f;

            foreach (var s in new[] { MatterState.Liquid, MatterState.Gas })
            {
                _rig.Motor.Teleport(_rig.Mgr.CurrentSpawnWorld);
                yield return Settle();
                yield return _rig.Bot.Switch(s);
                _rig.Motor.Teleport(onPlate);
                yield return new WaitForSeconds(2f);
                Assert.AreEqual(s, _rig.SM.CurrentState);
                Assert.Less(Vector3.Distance(new Vector3(_rig.Player.transform.position.x, 0f, _rig.Player.transform.position.z),
                    new Vector3(onPlate.x, 0f, onPlate.z)), 1.0f, s + " was not resting on the plate");
                Assert.IsFalse(plate.IsActive, s + " pressed Plate_1");
            }

            // Control: Solid on the same spot does press it.
            _rig.Motor.Teleport(_rig.Mgr.CurrentSpawnWorld);
            yield return Settle();
            yield return _rig.Bot.Switch(MatterState.Solid);
            _rig.Motor.Teleport(onPlate);
            yield return _rig.Bot.WaitFor(() => plate.IsActive, 2f, "Solid control presses Plate_1");
        }

        // ---------------- Chamber 2 ----------------

        [UnityTest]
        public IEnumerator C2_Gas_Cannot_Use_Slot()
        {
            yield return Rig(1);
            float z0 = ChamberRig.ChamberZ[1];
            yield return _rig.Bot.Switch(MatterState.Gas);
            yield return _rig.Bot.MoveTo(_rig.W(1, 3f, 0f, -4.5f));
            yield return _rig.Bot.Hold(new Vector2(0f, -1f), () => false, 3f, expectTimeout: true);
            Assert.Greater(_rig.Player.transform.position.z, z0 - 5.7f, "Gas went through the slot");
        }

        [UnityTest]
        public IEnumerator C2_Gas_Cannot_Fill_Socket()
        {
            yield return Rig(1);
            var socket = _rig.Get<LiquidSocket>(1, "Socket_2");
            yield return _rig.Bot.Switch(MatterState.Gas);
            _rig.Motor.Teleport(socket.transform.position + Vector3.up * 0.1f);
            yield return new WaitForSeconds(2f);
            Assert.AreEqual(MatterState.Gas, _rig.SM.CurrentState);
            Assert.IsFalse(socket.IsActive, "Gas filled Socket_2");

            // Control: the same spot as Liquid fills it.
            yield return _rig.Bot.Switch(MatterState.Liquid);
            yield return _rig.Bot.WaitFor(() => socket.IsActive, 2f, "Liquid control fills Socket_2");
        }

        // ---------------- Chamber 3 ----------------

        [UnityTest, Timeout(300000)]
        public IEnumerator C3_Solid_And_Liquid_Cannot_Leave_South_Half()
        {
            yield return Rig(2);
            float z0 = ChamberRig.ChamberZ[2];
            foreach (var s in new[] { MatterState.Solid, MatterState.Liquid })
            {
                _rig.Motor.Teleport(_rig.Mgr.CurrentSpawnWorld);
                yield return Settle();
                yield return _rig.Bot.Switch(s);
                // The divider (z -5) is six 2 m modules (centres x -5..5); push at every one.
                foreach (float x in new[] { -5f, -3f, -1f, 1f, 3f, 5f })
                {
                    _rig.Motor.Teleport(_rig.W(2, x, 0.1f, -3f));
                    yield return Settle(0.3f);
                    yield return _rig.Bot.Hold(new Vector2(0f, -1f), () => false, 2f, expectTimeout: true);
                    Assert.Greater(_rig.Player.transform.position.z, z0 - 4.7f, s + " got through the divider at x=" + x);
                }
            }
        }

        // ---------------- Chamber 4 ----------------

        [UnityTest]
        public IEnumerator C4_Liquid_Cannot_Enter_While_Heater_On()
        {
            yield return Rig(3);
            float z0 = ChamberRig.ChamberZ[3];
            var heater = _rig.Get<HazardZone>(3, "Heater_4");
            Assert.IsTrue(heater.IsActive, "heater should start live");
            yield return _rig.Bot.Switch(MatterState.Liquid);
            yield return _rig.Bot.MoveTo(_rig.W(3, -5f, 0f, -4.5f));
            yield return _rig.Bot.MoveTo(_rig.W(3, -5f, 0f, -9f), 0.45f, 6f, expectTimeout: true);
            yield return Settle(0.3f);
            Assert.AreEqual(MatterState.Gas, _rig.SM.CurrentState, "heater should evaporate Liquid");
            Assert.Greater(_rig.Player.transform.position.z, z0 - 7.7f, "Liquid got into the cage");
        }

        [UnityTest]
        public IEnumerator C4_Fuse_Not_Reachable_From_Outside_Cage()
        {
            yield return Rig(3);
            var heater = _rig.Get<HazardZone>(3, "Heater_4");

            // (a) Heater on, Solid pressed against the east glass at about (-1.4, -10.2).
            _rig.Motor.Teleport(_rig.W(3, 0f, 0.1f, -10.2f));
            yield return Settle();
            yield return _rig.Bot.Hold(new Vector2(-1f, 0f), () => false, 2f, expectTimeout: true);
            Assert.Less(_rig.Player.transform.position.x, 0.3f);
            Assert.Greater(_rig.Player.transform.position.x, -2.6f, "Solid got into the cage through the glass");
            Assert.IsFalse(_rig.Carry.TryPickup(), "picked up the fuse through the glass");

            // (b) Heater off (lever pulled), Solid pressed against the slot wall at about (-4, -7.4).
            _rig.Motor.Teleport(_rig.Mgr.CurrentSpawnWorld);   // set-up: step away from the glass so Gas fits
            yield return Settle();
            yield return Routes.C4GasToLever(_rig);
            Assert.IsFalse(heater.IsActive);
            _rig.Motor.Teleport(_rig.W(3, -4f, 0.1f, -5.5f));
            yield return Settle();
            yield return _rig.Bot.Switch(MatterState.Solid);
            yield return _rig.Bot.Hold(new Vector2(0f, -1f), () => false, 2f, expectTimeout: true);
            Assert.Greater(_rig.Player.transform.position.z, ChamberRig.ChamberZ[3] - 8.2f, "Solid got into the cage through the slot wall");
            Assert.IsFalse(_rig.Carry.TryPickup(), "picked up the fuse from outside the cage");
        }

        // ---------------- Chamber 5 ----------------

        [UnityTest]
        public IEnumerator C5_Gas_Cannot_Enter_Loft_Before_Circuit()
        {
            yield return Rig(4);
            var shutter = _rig.Get<SlidingDoor>(4, "Shutter_5");
            var lever = _rig.Get<ReleaseLever>(4, "Lever_5");
            Assert.IsFalse(shutter.IsOpen);
            yield return _rig.SwitchSettled(MatterState.Gas);
            yield return _rig.Bot.FlyTo(_rig.W(4, 0.4f, 2.8f, -7.0f));
            yield return _rig.Bot.FlyTo(_rig.W(4, 3.2f, 2.8f, -9f), 0.5f, 5f, expectTimeout: true);
            Assert.IsTrue(_rig.Bot.LastStepTimedOut, "Gas reached the loft");
            Assert.Less(_rig.Player.transform.position.x, 1.6f, "Gas entered the loft before the circuit");
            Assert.IsFalse(lever.IsActive);
        }

        [UnityTest]
        public IEnumerator C5_Gas_Cannot_Enter_Circuit_Room()
        {
            yield return Rig(4);
            float z0 = ChamberRig.ChamberZ[4];
            var socket = _rig.Get<LiquidSocket>(4, "Socket_5");
            yield return _rig.SwitchSettled(MatterState.Gas);
            yield return _rig.Bot.FlyTo(_rig.W(4, -3f, 0.5f, -4.5f));
            yield return _rig.Bot.FlyTo(_rig.W(4, -3f, 0.5f, -8f), 0.5f, 3f, expectTimeout: true);
            Assert.Greater(_rig.Player.transform.position.z, z0 - 5.7f, "Gas got through the slot");
            Assert.IsFalse(socket.IsActive);
        }

        [UnityTest, Timeout(300000)]
        public IEnumerator C5_Door_Needs_All_Three()
        {
            yield return Rig(4);
            var plate = _rig.Get<PressurePlate>(4, "Plate_5");
            var socket = _rig.Get<LiquidSocket>(4, "Socket_5");
            var lever = _rig.Get<ReleaseLever>(4, "Lever_5");
            var door = _rig.Get<SlidingDoor>(4, "Door_5");

            // A: plate + lever, no circuit (lever reached by a set-up teleport; the loft is otherwise sealed).
            yield return _rig.SwitchSettled(MatterState.Gas);
            _rig.Motor.Teleport(_rig.W(4, 4f, 2.8f, -8f));
            yield return _rig.Bot.WaitFor(() => lever.IsActive, 3f, "Lever_5.IsActive (teleported)");
            _rig.Motor.Teleport(_rig.W(4, 0f, 0.1f, -1.5f));
            yield return Settle();
            yield return _rig.Bot.Switch(MatterState.Solid);
            yield return Routes.C5CrateOn(_rig);
            yield return new WaitForSeconds(1.5f);
            Assert.IsTrue(plate.IsActive && lever.IsActive && !socket.IsActive);
            Assert.IsFalse(door.IsOpen, "door opened with plate + lever only");
            Assert.Less(door.Progress, 0.01f);

            // Fresh chamber for the circuit combinations.
            _rig.Mgr.ResetCurrentChamber();
            yield return null;
            yield return null;
            yield return Settle();
            plate = _rig.Get<PressurePlate>(4, "Plate_5");
            socket = _rig.Get<LiquidSocket>(4, "Socket_5");
            lever = _rig.Get<ReleaseLever>(4, "Lever_5");
            door = _rig.Get<SlidingDoor>(4, "Door_5");
            Assert.IsFalse(plate.IsActive || lever.IsActive || socket.IsActive, "reset left a source active");

            // B: plate + circuit, no lever.
            yield return Routes.C5CrateOn(_rig);
            yield return Routes.C5Circuit(_rig);
            yield return new WaitForSeconds(1.5f);
            Assert.IsTrue(plate.IsActive && socket.IsActive && !lever.IsActive);
            Assert.IsFalse(door.IsOpen, "door opened with plate + circuit only");

            // C: circuit + lever, plate released.
            yield return _rig.Bot.Switch(MatterState.Solid);
            yield return Routes.C5CrateOff(_rig);
            yield return Routes.C5LeverRoute(_rig);
            yield return new WaitForSeconds(1.5f);
            Assert.IsTrue(socket.IsActive && lever.IsActive && !plate.IsActive);
            Assert.IsFalse(door.IsOpen, "door opened with circuit + lever only");

            // Control: the third condition opens it.
            yield return Routes.C5CrateOn(_rig);
            yield return _rig.Bot.WaitFor(() => door.IsOpen, 3f, "Door_5.IsOpen with all three");
        }

        // ---------------- Reset ----------------

        [UnityTest, Timeout(300000)]
        public IEnumerator Reset_Each_Chamber()
        {
            for (int ch = 0; ch < 5; ch++)
            {
                yield return Rig(ch);
                yield return ActivateSomething(ch);
                var before = _rig.Ch(ch).GetComponentsInChildren<SignalSource>(true);
                Assert.IsTrue(before.Any(s => s.IsActive), "chamber " + (ch + 1) + ": set-up activated nothing");
                var oldInstance = _rig.Ch(ch).gameObject;

                _rig.Mgr.ResetCurrentChamber();
                yield return null;
                yield return null;
                yield return Settle();

                var fresh = _rig.Ch(ch);
                Assert.AreNotSame(oldInstance, fresh.gameObject, "chamber " + (ch + 1) + " not re-instantiated");
                var sources = fresh.GetComponentsInChildren<SignalSource>(true);
                Assert.Greater(sources.Length, 0);
                foreach (var s in sources)
                    Assert.IsFalse(s.IsActive, "chamber " + (ch + 1) + ": " + s.name + " still active after reset");
                Vector3 spawn = _rig.Mgr.CurrentSpawnWorld;
                Vector3 p = _rig.Player.transform.position;
                Assert.Less(Vector2.Distance(new Vector2(p.x, p.z), new Vector2(spawn.x, spawn.z)), 0.5f,
                    "chamber " + (ch + 1) + ": player not at spawn after reset");
                Assert.AreEqual(MatterState.Solid, _rig.SM.CurrentState);
                Assert.IsFalse(_rig.Carry.IsHolding);

                _rig.Cleanup();
                _rig = null;
            }
        }

        private IEnumerator ActivateSomething(int ch)
        {
            var b = _rig.Bot;
            switch (ch)
            {
                case 0: // push the crate / stand on the plate
                    _rig.Motor.Teleport(_rig.Get<PressurePlate>(0, "Plate_1").transform.position + Vector3.up * 0.1f);
                    break;
                case 1: // Liquid in the basin
                    yield return b.Switch(MatterState.Liquid);
                    _rig.Motor.Teleport(_rig.Get<LiquidSocket>(1, "Socket_2").transform.position + Vector3.up * 0.1f);
                    break;
                case 2: // Gas pulls the lever
                    yield return b.Switch(MatterState.Gas);
                    _rig.Motor.Teleport(_rig.W(2, 3.6f, 2.9f, -10.75f));
                    break;
                case 3: // lever, then seat the fuse
                    yield return b.Switch(MatterState.Gas);
                    _rig.Motor.Teleport(_rig.W(3, -4.5f, 1.2f, -10.8f));
                    yield return b.WaitFor(() => _rig.Get<ReleaseLever>(3, "Lever_4").IsActive, 3f, "Lever_4.IsActive");
                    _rig.Motor.Teleport(_rig.W(3, -4.5f, 0.1f, -9.6f));
                    yield return Settle();
                    yield return b.Switch(MatterState.Solid);
                    Assert.IsTrue(_rig.Carry.TryPickup(), "fuse pickup failed");
                    _rig.Motor.Teleport(_rig.W(3, 3f, 0.1f, -10.5f));
                    yield return Settle();
                    Assert.IsTrue(_rig.Carry.TryApply(), "fuse not accepted");
                    break;
                case 4: // Gas pulls the lever
                    yield return _rig.SwitchSettled(MatterState.Gas);
                    _rig.Motor.Teleport(_rig.W(4, 4f, 2.8f, -8f));
                    break;
            }
            yield return new WaitForSeconds(0.8f);
        }
    }
}
