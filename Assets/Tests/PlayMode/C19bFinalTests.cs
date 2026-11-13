using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Text;
using NUnit.Framework;
using Stateless.Player;
using Stateless.World;
using UnityEngine;
using UnityEngine.TestTools;

namespace Stateless.Tests
{
    /// <summary>
    /// C19b final verification (all Explicit): character strips -> Screenshots/Character/final, Wing A stills -> Screenshots/WingA/final,
    /// frame-time measurement -> Logs/C19b_perf.txt. Run with --include-explicit true --filter C19b_...
    /// </summary>
    public class C19bFinalTests
    {
        [UnityTearDown]
        public IEnumerator RestoreScene() { Time.captureDeltaTime = 0f; Time.timeScale = 1f; yield return SceneIsolation.RestoreEmpty(); }

        private const string T = "final";

        // ---------------------------------------------------------------- character strips
        [UnityTest, Explicit("Strips only"), Timeout(900000)]
        public IEnumerator C19b_Strips_Morphs()
        {
            var S = MatterState.Solid; var L = MatterState.Liquid; var G = MatterState.Gas;
            var pairs = new[] { (S, L), (L, S), (S, G), (G, S), (L, G), (G, L) };
            foreach (var p in pairs) yield return FrameStrip.MorphStrip(T, p.Item1, p.Item2);
            foreach (var p in pairs) yield return FrameStrip.MorphStripGameplay(T, p.Item1, p.Item2);
            yield return FrameStrip.InterruptStrip(T, S, L, S, 150);
            yield return FrameStrip.InterruptStrip(T, S, L, G, 100);
            yield return FrameStrip.InterruptStrip(T, L, G, L, 150);
            yield return FrameStrip.InterruptStrip(T, G, S, G, 120);
            yield return FrameStrip.InterruptStrip(T, G, S, L, 200);
            yield return FrameStrip.InterruptStrip(T, L, S, G, 60);
        }

        [UnityTest, Explicit("Strips only"), Timeout(900000)]
        public IEnumerator C19b_Strips_StatesAndMotion()
        {
            var S = MatterState.Solid; var L = MatterState.Liquid; var G = MatterState.Gas;
            foreach (var s in new[] { S, L, G }) yield return FrameStrip.IdleStrip(T, s);
            foreach (var s in new[] { S, L, G }) yield return FrameStrip.IdleStripGameplay(T, s);
            foreach (var s in new[] { S, L, G }) yield return FrameStrip.IdleCloseStrip(T, s);
            foreach (var s in new[] { S, L, G }) yield return FrameStrip.DeathStrip(T, s);
            yield return FrameStrip.ReformStrip(T, S);
            yield return FrameStrip.PushStrip(T);
            yield return FrameStrip.PushLoopStrip(T);
            yield return FrameStrip.PushReleaseStrip(T);
            yield return FrameStrip.PickupStrip(T);
            yield return FrameStrip.RunStrip(T);
            yield return FrameStrip.FidgetStrip(T);
            yield return FrameStrip.RefuseStrip(T);
            yield return FrameStrip.BlinkCloseup(T);
            foreach (var s in new[] { S, L, G }) yield return FrameStrip.ExpressionSheet(T, s);
            yield return FrameStrip.FlyStrip(T, "Fly_Gas", false);
            yield return FrameStrip.ShadowStill(T, "Shadow_Solid", S, new Vector3(0f, 0.1f, -2f));
        }

        // ---------------------------------------------------------------- Wing A stills
        private static IEnumerator Shot(string name)
        {
            yield return new WaitForEndOfFrame();
            var tex = ScreenCapture.CaptureScreenshotAsTexture();
            Directory.CreateDirectory("Screenshots/WingA/final");
            File.WriteAllBytes("Screenshots/WingA/final/" + name + ".png", tex.EncodeToPNG());
            Debug.Log("[C19b] shot " + name + " " + tex.width + "x" + tex.height);
            UnityEngine.Object.Destroy(tex);
        }

        private static IEnumerator Wait(float s) { yield return new WaitForSeconds(s); }

        [UnityTest, Explicit("Screenshots only"), Timeout(900000)]
        public IEnumerator C19b_WingA_Stills()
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

        // ---------------------------------------------------------------- performance
        private sealed class Series
        {
            public string Name; public float[] Ms;
            public double Mean { get { return Ms.Average(); } }
            public double Max { get { return Ms.Max(); } }
            public double P99 { get { var s = Ms.OrderBy(x => x).ToArray(); return s[Mathf.Min(s.Length - 1, (int)(s.Length * 0.99))]; } }
        }

        private static IEnumerator Measure(Series s, float seconds)
        {
            var list = new System.Collections.Generic.List<float>();
            float t = 0f;
            yield return null;
            while (t < seconds)
            {
                list.Add(Time.unscaledDeltaTime * 1000f);
                t += Time.unscaledDeltaTime;
                yield return null;
            }
            s.Ms = list.ToArray();
        }

        private static readonly string[] VisualTypes =
        {
            "PlayerMorph", "RobotFormVisual", "LiquidVisual", "GasCloudVisual", "PlayerEyes", "SolidVisualController",
            "StateTransitionFx", "PlayerGroundShadow", "MorphParticles", "PushAssist",
        };

        private static void SetVisuals(GameObject player, bool on)
        {
            foreach (var mb in player.GetComponentsInChildren<MonoBehaviour>(true))
                if (mb != null && VisualTypes.Contains(mb.GetType().Name)) mb.enabled = on;
            foreach (var a in player.GetComponentsInChildren<Animator>(true)) a.enabled = on;
            foreach (var r in player.GetComponentsInChildren<Renderer>(true)) r.forceRenderingOff = !on;
            foreach (var ps in player.GetComponentsInChildren<ParticleSystem>(true))
            {
                if (!on) ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                var em = ps.emission; em.enabled = on;
            }
        }

        private static string cycleName(int k) { return k + ":"; }

        [UnityTest, Explicit("Perf only"), Timeout(900000)]
        public IEnumerator C19b_Perf()
        {
            Time.timeScale = 1f;
            Application.targetFrameRate = -1;
            QualitySettings.vSyncCount = 0;
            yield return SceneIsolation.LoadWingA();
            var r = ChamberRig.FromScene();
            var sb = new StringBuilder();
            sb.AppendLine("C19b perf, Wing_A play mode, Editor, vsync off, targetFrameRate -1. Frame times from Time.unscaledDeltaTime (ms).");
            sb.AppendLine("Resolution " + Screen.width + "x" + Screen.height + ", GPU " + SystemInfo.graphicsDeviceName + ", CPU " + SystemInfo.processorType);

            foreach (var cfg in new[] { new { n = "visuals ON (run 1)", on = true }, new { n = "visuals OFF (run 1)", on = false }, new { n = "visuals ON (run 2)", on = true }, new { n = "visuals OFF (run 2)", on = false } })
            {
                sb.AppendLine("== " + cfg.n);
                SetVisuals(r.Player, cfg.on);
                double idleSum = 0; int n = 0;
                foreach (var st in new[] { MatterState.Solid, MatterState.Liquid, MatterState.Gas })
                {
                    r.SM.ForceSwitch(st);
                    r.Motor.Teleport(r.Mgr.CurrentSpawnWorld + (st == MatterState.Gas ? Vector3.up * 1.5f : Vector3.zero));
                    yield return new WaitForSeconds(1.5f);
                    var s = new Series { Name = "idle " + st };
                    yield return Measure(s, 5f);
                    idleSum += s.Mean; n++;
                    sb.AppendLine(string.Format("  {0,-12} frames {1,5}  mean {2:F3} ms  p99 {3:F3}  max {4:F3}", s.Name, s.Ms.Length, s.Mean, s.P99, s.Max));
                }
                double idleMean = idleSum / n;
                r.SM.ForceSwitch(MatterState.Solid);
                r.Motor.Teleport(r.Mgr.CurrentSpawnWorld);
                yield return new WaitForSeconds(1f);
                var cycle = new[] { MatterState.Liquid, MatterState.Gas, MatterState.Solid };
                var m = new Series { Name = "20 morphs" }; int gc0 = GC.CollectionCount(0); long mem0 = GC.GetTotalMemory(false);
                int sw = 0; float next = 0f, clock = 0f;
                var list = new System.Collections.Generic.List<float>(); var perMorph = new float[21]; var perMorphAt = new int[21];
                yield return null;
                while (sw < 20 || clock < next + 0.45f)
                {
                    float dt = Time.unscaledDeltaTime;
                    if (sw < 20 && clock >= next) { r.SM.ForceSwitch(cycle[sw % 3]); sw++; next = clock + 0.42f; }
                    list.Add(dt * 1000f); clock += dt; if (dt * 1000f > perMorph[sw]) { perMorph[sw] = dt * 1000f; perMorphAt[sw] = (int)((clock - (next - 0.42f)) * 1000f); }
                    yield return null;
                }
                m.Ms = list.ToArray(); sb.AppendLine("  GC gen0 collections during morphs: " + (GC.CollectionCount(0) - gc0) + ", managed heap delta KB: " + ((GC.GetTotalMemory(false) - mem0) / 1024));
                int over = m.Ms.Count(x => x > idleMean + 2.0);
                sb.AppendLine(string.Format("  {0,-12} frames {1,5}  mean {2:F3} ms  p99 {3:F3}  max {4:F3}  | idle mean {5:F3}; max-idle {6:F3}; frames > idle+2ms: {7}",
                    m.Name, m.Ms.Length, m.Mean, m.P99, m.Max, idleMean, m.Max - idleMean, over));
                sb.AppendLine("  per-morph max frame (ms @ms-after-switch): " + string.Join(", ", Enumerable.Range(1, 20).Select(k => cycleName(k) + perMorph[k].ToString("F1") + "@" + perMorphAt[k])));
                yield return new WaitForSeconds(1f);
            }
            SetVisuals(r.Player, true);
            File.WriteAllText("Logs/C19b_perf.txt", sb.ToString());
            Debug.Log("[C19b-PERF]\n" + sb);
        }
    }
}
