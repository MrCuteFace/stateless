using System.Collections;
using System.IO;
using NUnit.Framework;
using Stateless.Player;
using Stateless.World;
using UnityEngine;
using UnityEngine.TestTools;

namespace Stateless.Tests
{
    /// <summary>E1 presentation pass (all Explicit): Wing A stills -> Screenshots/WingA/E1. Run with --include-explicit true --filter E1_</summary>
    public class E1Tests
    {
        [UnityTearDown]
        public IEnumerator RestoreScene() { Time.captureDeltaTime = 0f; Time.timeScale = 1f; yield return SceneIsolation.RestoreEmpty(); }

        // ---------------------------------------------------------------- Wing A stills
        private static IEnumerator Shot(string name)
        {
            yield return new WaitForEndOfFrame();
            var tex = ScreenCapture.CaptureScreenshotAsTexture();
            Directory.CreateDirectory("Screenshots/WingA/E1");
            File.WriteAllBytes("Screenshots/WingA/E1/" + name + ".png", tex.EncodeToPNG());
            Debug.Log("[E1] shot " + name + " " + tex.width + "x" + tex.height);
            UnityEngine.Object.Destroy(tex);
        }

        private static IEnumerator Wait(float s) { yield return new WaitForSeconds(s); }

        [UnityTest, Explicit("Screenshots only"), Timeout(900000)]
        public IEnumerator E1_WingA_Stills()
        {
            Time.timeScale = 1f;
            yield return SceneIsolation.LoadWingA();
            var r = ChamberRig.FromScene();
            var b = r.Bot;
            yield return Wait(1.5f);

            // ---- C1
            yield return Shot("c1_spawn");
            var plate1 = r.Get<PressurePlate>(0, "Plate_1");
            var door1 = r.Get<SlidingDoor>(0, "Door_1");
            yield return b.MoveTo(r.W(0, 5.0f, 0f, -2.0f));
            yield return b.MoveTo(r.W(0, 5.0f, 0f, -4.0f));
            yield return b.Hold(new Vector2(-1f, 0f), () => plate1.IsActive, 8f);
            yield return b.WaitFor(() => door1.Progress > 0.8f, 4f, "Door_1");
            yield return Wait(0.5f);
            yield return Shot("c1_mid_crate_on_plate");
            yield return b.MoveTo(r.W(0, 0f, 0f, -8.5f));
            yield return b.MoveTo(r.W(0, 0f, 0f, -11.6f));
            yield return Wait(1.5f);

            // ---- C2
            yield return Shot("c2_spawn");
            var socket2 = r.Get<LiquidSocket>(1, "Socket_2");
            var door2 = r.Get<SlidingDoor>(1, "Door_2");
            yield return b.Switch(MatterState.Liquid);
            yield return b.MoveTo(r.W(1, 3f, 0f, -4.5f));
            yield return b.MoveTo(r.W(1, 3f, 0f, -7.4f));
            yield return Shot("c2_mid_liquid_through_slot");
            yield return b.Switch(MatterState.Solid);
            yield return b.MoveTo(r.W(1, -2.5f, 0f, -8f));
            yield return b.MoveTo(r.W(1, -4f, 0f, -8f));
            yield return b.Switch(MatterState.Liquid);
            yield return b.WaitFor(() => socket2.IsActive, 2f, "Socket_2");
            yield return Wait(0.6f);
            yield return Shot("c2_mid_liquid_in_socket");
            yield return b.Switch(MatterState.Solid);
            yield return b.WaitFor(() => door2.Progress > 0.8f, 4f, "Door_2");
            yield return b.MoveTo(r.W(1, -1.5f, 0f, -11f));
            yield return b.MoveTo(r.W(1, 0f, 0f, -11.2f));
            yield return b.MoveTo(r.W(1, 0f, 0f, -13.6f));
            yield return Wait(1.5f);

            // ---- C3
            yield return Shot("c3_spawn");
            var lever3 = r.Get<ReleaseLever>(2, "Lever_3");
            var door3 = r.Get<SlidingDoor>(2, "Door_3");
            yield return b.Switch(MatterState.Gas);
            yield return b.FlyTo(r.W(2, 1f, 2.8f, -3.5f));
            yield return b.FlyTo(r.W(2, 1f, 2.8f, -5.7f));
            yield return Shot("c3_mid_gas_over_fan");
            yield return b.FlyTo(r.W(2, -0.5f, 2.9f, -10.75f));
            yield return b.FlyTo(r.W(2, 3.6f, 2.9f, -10.75f));
            yield return b.WaitFor(() => lever3.IsActive, 3f, "Lever_3");
            yield return Wait(0.5f);
            yield return Shot("c3_mid_gas_at_lever");
            yield return b.FlyTo(r.W(2, 0f, 1.0f, -10.6f));
            yield return b.Switch(MatterState.Solid);
            yield return b.WaitFor(() => door3.Progress > 0.8f, 4f, "Door_3");
            yield return b.MoveTo(r.W(2, 0f, 0f, -13.6f));
            yield return Wait(1.5f);

            // ---- C4
            yield return Shot("c4_spawn");
            yield return Routes.C4GasToLever(r);
            yield return Wait(0.5f);
            yield return Shot("c4_mid_gas_at_lever_heater_off");
            var door4 = r.Get<SlidingDoor>(3, "Door_4");
            yield return b.FlyTo(r.W(3, -4.6f, 0.7f, -9.4f));
            yield return b.Switch(MatterState.Solid);
            yield return b.MoveTo(r.W(3, -4.5f, 0f, -9.6f));
            r.Carry.TryPickup();
            yield return Wait(1.0f);
            yield return Shot("c4_mid_carrying_fuse");
            yield return b.Switch(MatterState.Liquid);
            yield return b.MoveTo(r.W(3, -5f, 0f, -9f));
            yield return b.MoveTo(r.W(3, -5f, 0f, -6.4f));
            yield return b.MoveTo(r.W(3, -5f, 0f, -4.5f));
            yield return b.Switch(MatterState.Solid);
            yield return b.MoveTo(r.W(3, 3f, 0f, -10.5f));
            r.Carry.TryApply();
            yield return b.WaitFor(() => door4.Progress > 0.8f, 4f, "Door_4");
            yield return Wait(0.4f);
            yield return Shot("c4_mid_fuse_socketed");
            yield return b.MoveTo(r.W(3, 0f, 0f, -10.5f));
            yield return b.MoveTo(r.W(3, 0f, 0f, -13.6f));
            yield return Wait(1.5f);

            // ---- C5
            yield return Shot("c5_spawn");
            yield return Routes.C5Circuit(r);
            yield return Wait(0.5f);
            yield return Shot("c5_mid_circuit_done");
            yield return Routes.C5LeverRoute(r);
            yield return Routes.C5CrateOn(r);
            yield return Wait(1.2f);
            yield return Shot("c5_mid_all_on_fan_running");
            yield return Routes.C5Exit(r);
            yield return Wait(1.5f);

            // ---- C6
            yield return Shot("c6_spawn");
            yield return b.MoveTo(r.W(5, 0f, 0f, -2.2f));
            yield return Wait(0.3f);
            yield return Shot("c6_mid_approach_exit");
            yield return b.MoveTo(r.W(5, 0f, 0f, -3.4f));
            yield return Wait(1.5f);
            yield return Shot("c6_end_card");
        }



        [UnityTest, Explicit("Diag only"), Timeout(900000)]
        public IEnumerator E1_Diag()
        {
            Time.timeScale = 1f;
            yield return SceneIsolation.LoadWingA();
            var r = ChamberRig.FromScene();
            var b = r.Bot;
            yield return Wait(1.0f);
            var plate1 = r.Get<PressurePlate>(0, "Plate_1");
            var door1 = r.Get<SlidingDoor>(0, "Door_1");
            yield return b.MoveTo(r.W(0, 5.0f, 0f, -2.0f));
            yield return b.MoveTo(r.W(0, 5.0f, 0f, -4.0f));
            yield return b.Hold(new Vector2(-1f, 0f), () => plate1.IsActive, 8f);
            yield return b.WaitFor(() => door1.Progress > 0.8f, 4f, "Door_1");
            yield return b.MoveTo(r.W(0, 0f, 0f, -8.5f));
            yield return b.MoveTo(r.W(0, 0f, 0f, -11.6f));
            yield return Wait(1.5f);
            var cam = Camera.main;
            Debug.Log("[E1diag] cam " + cam.transform.position + " player " + r.Player.transform.position);
            var fade = cam.GetComponent<Stateless.Cameras.CameraOccluderFade>();
            var occ = (System.Collections.IDictionary)typeof(Stateless.Cameras.CameraOccluderFade).GetField("_occluders", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).GetValue(fade);
            foreach (System.Collections.DictionaryEntry kv in occ)
            {
                var rr = (Renderer)kv.Key;
                var t = kv.Value.GetType();
                float a = (float)t.GetField("Alpha").GetValue(kv.Value);
                Debug.Log("[E1diag] occ " + rr.transform.root.name + "/" + rr.transform.parent?.name + "/" + rr.name + " alpha " + a + " mats " + string.Join(",", System.Array.ConvertAll(rr.sharedMaterials, m => m.name + ":" + m.shader.name + ":q" + m.renderQueue)));
            }
            foreach (var fw in Stateless.Cameras.FadeWithEnvironment.All)
                foreach (var rr in fw.Renderers)
                    Debug.Log("[E1diag] marker " + fw.name + " in " + fw.transform.parent?.name + " r " + rr.name + " enabled " + rr.enabled + " bounds " + rr.bounds + " mat " + rr.sharedMaterial.name);
        }


        [UnityTest, Explicit("Diag only"), Timeout(900000)]
        public IEnumerator E1_Fan()
        {
            Time.timeScale = 1f;
            yield return SceneIsolation.LoadWingA();
            var r = ChamberRig.FromScene();
            r.Mgr.SetCurrent(4);
            r.SM.ForceSwitch(MatterState.Solid);
            r.Motor.Teleport(r.W(4, 0f, 0.1f, -3.5f));
            var fan5 = r.Get<DraftZone>(4, "Fan_5");
            fan5.SetPowered(false);
            yield return Wait(2.5f);
            yield return Shot("f_c5_fan_off");
            fan5.SetPowered(true);
            yield return Wait(2.0f);
            yield return Shot("f_c5_fan_on");
            r.Mgr.SetCurrent(2);
            r.SM.ForceSwitch(MatterState.Solid);
            r.Motor.Teleport(r.W(2, 0f, 0.1f, -3.0f));
            var fan3 = r.Get<DraftZone>(2, "Fan_3");
            fan3.SetPowered(false);
            yield return Wait(2.5f);
            yield return Shot("f_c3_fan_off");
            fan3.SetPowered(true);
            yield return Wait(2.0f);
            yield return Shot("f_c3_fan_on");
        }


        [UnityTest, Explicit("Diag only"), Timeout(900000)]
        public IEnumerator E1_Lamps()
        {
            Time.timeScale = 1f;
            yield return SceneIsolation.LoadWingA();
            var r = ChamberRig.FromScene();
            r.Mgr.SetCurrent(4);
            r.SM.ForceSwitch(MatterState.Solid);
            r.Motor.Teleport(r.W(4, 0f, 0.1f, -12.0f));
            yield return Wait(2.5f);
            yield return Shot("l_c5_lamps_off");
            foreach (var n in new[] { "Lamp_5A", "Lamp_5B", "Lamp_5C" }) r.Get<SignalLamp>(4, n).SetPowered(true);
            yield return Wait(1.5f);
            yield return Shot("l_c5_lamps_on");
            foreach (var rr in r.Ch(4).Find("Fan_5").GetComponentsInChildren<Renderer>())
                foreach (var m in rr.sharedMaterials)
                    Debug.Log("[E1diag] fan " + rr.name + " " + m.name + " base " + (m.HasProperty("_BaseColor") ? m.GetColor("_BaseColor").ToString() : "-") + " emis " + (m.HasProperty("_EmissionColor") ? m.GetColor("_EmissionColor").ToString() : "-") + " surf " + (m.HasProperty("_Surface") ? m.GetFloat("_Surface") : -1f) + " q " + m.renderQueue + " enabled " + rr.enabled + " forceOff " + rr.forceRenderingOff + " type " + rr.GetType().Name);
        }

        [UnityTest, Explicit("Screenshots only"), Timeout(900000)]
        public IEnumerator E1_Quick()
        {
            Time.timeScale = 1f;
            yield return SceneIsolation.LoadWingA();
            var r = ChamberRig.FromScene();
            for (int i = 0; i < 6; i++)
            {
                r.Mgr.SetCurrent(i);
                r.SM.ForceSwitch(MatterState.Solid);
                r.Motor.Teleport(r.Mgr.CurrentSpawnWorld);
                yield return Wait(2.5f);
                yield return Shot("q_c" + (i + 1) + "_spawn");
            }
            r.Mgr.SetCurrent(2);
            r.SM.ForceSwitch(MatterState.Gas);
            r.Motor.Teleport(r.W(2, 3.6f, 2.9f, -10.75f));
            yield return Wait(2.5f);
            yield return Shot("q_c3_gas_at_lever");
            r.Mgr.SetCurrent(4);
            r.SM.ForceSwitch(MatterState.Solid);
            r.Motor.Teleport(r.W(4, 0f, 0.1f, -4f));
            yield return Wait(2.5f);
            yield return Shot("q_c5_mid");
        }
    }
}
