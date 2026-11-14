using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using NUnit.Framework;
using Stateless.Player;
using Stateless.World;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.TestTools;

namespace Stateless.Tests
{
    /// <summary>C20 evidence and diagnostics (all Explicit). Run with --include-explicit true --filter C20_</summary>
    public class C20Tests
    {
        [UnityTearDown]
        public IEnumerator RestoreScene() { Time.captureDeltaTime = 0f; Time.timeScale = 1f; Stateless.Cameras.FollowCamera.GlideEnabled = true; yield return SceneIsolation.RestoreEmpty(); }

        private static IEnumerator Wait(float s) { yield return new WaitForSeconds(s); }

        private static float MeanLum(Texture2D t, out Color mean)
        {
            var px = t.GetPixels(); double r = 0, g = 0, b = 0;
            for (int i = 0; i < px.Length; i += 7) { r += px[i].r; g += px[i].g; b += px[i].b; }
            int n = (px.Length + 6) / 7; mean = new Color((float)(r / n), (float)(g / n), (float)(b / n));
            return 0.2126f * mean.r + 0.7152f * mean.g + 0.0722f * mean.b;
        }

        private static void SaveHalf(Texture2D src, string path)
        {
            File.WriteAllBytes(path, src.EncodeToPNG());
        }

        [UnityTest, Explicit("Diagnostic"), Timeout(900000)]
        public IEnumerator C20_GlideDiag()
        {
            Time.timeScale = 1f;
            yield return SceneIsolation.LoadWingA();
            var r = ChamberRig.FromScene();
            yield return Wait(1.5f);
            r.Mgr.SetCurrent(1);
            r.SM.ForceSwitch(MatterState.Solid);
            r.Motor.Teleport(r.W(1, 0f, 0.1f, -11.4f));
            yield return Wait(2.5f);
            var cam = Camera.main;
            var fc = cam.GetComponent<Stateless.Cameras.FollowCamera>();
            var t = typeof(Stateless.Cameras.FollowCamera);
            const System.Reflection.BindingFlags bf = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
            t.GetField("glideHold", bf).SetValue(fc, 1000f);
            t.GetField("glideDuration", bf).SetValue(fc, 2000f);
            r.Mgr.SetCurrent(2);
            r.Motor.Teleport(r.Mgr.CurrentSpawnWorld);
            yield return Wait(1.5f);
            Debug.Log("[C20] glide weight " + fc.GlideWeight + " pos " + cam.transform.position + " fov " + cam.fieldOfView);
            var data = cam.GetUniversalAdditionalCameraData();
            var lights = Object.FindObjectsByType<Light>(FindObjectsSortMode.None);
            Debug.Log("[C20] fog " + RenderSettings.fog + " start " + RenderSettings.fogStartDistance + " end " + RenderSettings.fogEndDistance + " ambientMode " + RenderSettings.ambientMode + " vols " + Object.FindObjectsByType<Volume>(FindObjectsSortMode.None).Length);
            foreach (var l in lights) if (l.type == LightType.Directional) Debug.Log("[C20] dir light " + l.name + " int " + l.intensity + " shadows " + l.shadows);
            var rp = (UniversalRenderPipelineAsset)GraphicsSettings.currentRenderPipeline;
            Debug.Log("[C20] shadowDistance " + rp.shadowDistance + " cascades " + rp.shadowCascadeCount + " hdr " + rp.supportsHDR + " renderScale " + rp.renderScale);

            string[] names = { "base", "nofog", "nopost", "noshadow", "noAO" };
            for (int v = 0; v < names.Length; v++)
            {
                bool fog = RenderSettings.fog; bool pp = data.renderPostProcessing;
                var shadows = new System.Collections.Generic.List<(Light, LightShadows)>();
                if (v == 1) RenderSettings.fog = false;
                if (v == 2) data.renderPostProcessing = false;
                if (v == 3) foreach (var l in lights) { shadows.Add((l, l.shadows)); l.shadows = LightShadows.None; }
                if (v == 4) SetAO(false);
                yield return null; yield return null;
                yield return new WaitForEndOfFrame();
                var tex = ScreenCapture.CaptureScreenshotAsTexture();
                float lum = MeanLum(tex, out var mean);
                Debug.Log("[C20] variant " + names[v] + " meanLum " + lum.ToString("0.000") + " mean " + mean);
                SaveHalf(tex, "Screenshots/WingA/C20/diag_" + names[v] + ".png");
                Object.Destroy(tex);
                RenderSettings.fog = fog; data.renderPostProcessing = pp;
                foreach (var (l, s) in shadows) l.shadows = s;
                if (v == 4) SetAO(true);
            }
        }


        // ---------------------------------------------------------------- C20 strips (after)
        private const string T = "C20";

        [UnityTest, Explicit("Strips only"), Timeout(900000)]
        public IEnumerator C20_Strips_Morphs()
        {
            var S = MatterState.Solid; var L = MatterState.Liquid; var G = MatterState.Gas;
            yield return FrameStrip.MorphStrip(T, L, S);
            yield return FrameStrip.MorphStrip(T, G, S);
            yield return FrameStrip.MorphStrip(T, S, G);
            yield return FrameStrip.MorphStrip(T, L, G);
            yield return FrameStrip.MorphStripGameplay(T, L, S);
            yield return FrameStrip.MorphStripGameplay(T, G, S);
            yield return FrameStrip.MorphStripGameplay(T, S, G);
            yield return FrameStrip.MorphStripGameplay(T, S, L);
        }

        [UnityTest, Explicit("Strips only"), Timeout(900000)]
        public IEnumerator C20_Strips_States()
        {
            var S = MatterState.Solid; var L = MatterState.Liquid; var G = MatterState.Gas;
            yield return FrameStrip.DeathStrip(T, S);
            yield return FrameStrip.ReformStrip(T, S);
            yield return FrameStrip.IdleStrip(T, L);
            yield return FrameStrip.IdleStripGameplay(T, G);
            yield return FrameStrip.IdleStripGameplay(T, L);
            foreach (var s in new[] { S, L, G }) yield return FrameStrip.IdleBlinkStrip(T, s);
        }


        // ---------------------------------------------------------------- C20 perf: which markers make the morph spikes?
#if UNITY_EDITOR
        private sealed class Agg { public double Sum, Max; public int N; public int FirstMorphN; }

        [UnityTest, Explicit("Profiling"), Timeout(900000)]
        public IEnumerator C20_Perf() { yield return PerfRun("run"); }

        private IEnumerator PerfRun(string tag)
        {
            Time.timeScale = 1f; Application.targetFrameRate = -1; QualitySettings.vSyncCount = 0;
            yield return SceneIsolation.LoadWingA();
            var r = ChamberRig.FromScene();
            var sb = new System.Text.StringBuilder();
                        sb.AppendLine("C20 perf (" + tag + "): Editor Wing_A, main-thread self time per marker (ms), spike = frame > idle mean + 1.5 ms");
            r.SM.ForceSwitch(MatterState.Solid); r.Motor.Teleport(r.Mgr.CurrentSpawnWorld);
            yield return new WaitForSeconds(2f);
            UnityEditorInternal.ProfilerDriver.ClearAllFrames();
            UnityEngine.Profiling.Profiler.enabled = true;
            UnityEditorInternal.ProfilerDriver.enabled = true;
            yield return null; yield return null;

            // idle baseline
            var idleMs = new System.Collections.Generic.List<float>();
            var idleAgg = new System.Collections.Generic.Dictionary<string, Agg>();
            for (int i = 0; i < 240; i++)
            {
                yield return null;
                idleMs.Add(Time.unscaledDeltaTime * 1000f);
                Accumulate(UnityEditorInternal.ProfilerDriver.lastFrameIndex, idleAgg, false);
            }
            double idleMean = 0; foreach (var v in idleMs) idleMean += v; idleMean /= idleMs.Count;

            // 12 morphs
            var spikeAgg = new System.Collections.Generic.Dictionary<string, Agg>();
            var cycle = new[] { MatterState.Liquid, MatterState.Solid, MatterState.Gas, MatterState.Solid, MatterState.Liquid, MatterState.Gas, MatterState.Liquid, MatterState.Solid, MatterState.Gas, MatterState.Solid, MatterState.Liquid, MatterState.Solid };
            var forceMs = new List<float>(); var worst = new float[cycle.Length]; var worstAt = new int[cycle.Length];
            int spikeFrames = 0, framesSeen = 0; int sw = 0; float clock = 0f, next = 0f; float morphStart = 0f;
            yield return null;
            while (sw < cycle.Length || clock < next + 0.4f)
            {
                float dt = Time.unscaledDeltaTime * 1000f;
                int fi = UnityEditorInternal.ProfilerDriver.lastFrameIndex;
                int cur = Mathf.Max(0, sw - 1);
                if (sw > 0 && dt > worst[cur]) { worst[cur] = dt; worstAt[cur] = (int)((clock - morphStart) * 1000f); }
                framesSeen++; if (sw > 0 && dt > idleMean + 1.5) spikeFrames++;
                if (sw > 0 && dt > idleMean + 1.5) Accumulate(fi, spikeAgg, true, sw == 1);
                if (sw < cycle.Length && clock >= next) { var swt = System.Diagnostics.Stopwatch.StartNew(); r.SM.ForceSwitch(cycle[sw]); swt.Stop(); forceMs.Add((float)swt.Elapsed.TotalMilliseconds); sw++; next = clock + 0.7f; morphStart = clock; }
                clock += dt / 1000f;
                yield return null;
            }
            UnityEngine.Profiling.Profiler.enabled = false;
            sb.AppendLine("idle mean frame " + idleMean.ToString("F2") + " ms");
            sb.AppendLine("worst frame per morph (ms @ms after switch): " + string.Join(", ", System.Linq.Enumerable.Range(0, cycle.Length).Select(k => cycle[k].ToString()[0] + ":" + worst[k].ToString("F1") + "@" + worstAt[k])));
            sb.AppendLine("ForceSwitch call duration per morph (ms): " + string.Join(", ", forceMs.Select(x => x.ToString("F2"))));
            sb.AppendLine("spike frames (> idle+1.5 ms): " + spikeFrames + " of " + framesSeen);
            sb.AppendLine("Top markers in spike frames (self ms: max / mean over spike frames / idle mean per frame / count / count in FIRST morph):");
            var rows = new System.Collections.Generic.List<KeyValuePair<string, Agg>>(spikeAgg);
            rows.Sort((a, b) => b.Value.Max.CompareTo(a.Value.Max));
            for (int i = 0; i < rows.Count && i < 22; i++)
            {
                var k = rows[i]; idleAgg.TryGetValue(k.Key, out var ia);
                sb.AppendLine(string.Format("  {0,-60} max {1,6:F2}  mean {2,6:F2}  idle {3,6:F3}  n {4}  firstMorph {5}", k.Key, k.Value.Max, k.Value.Sum / Mathf.Max(1, k.Value.N), ia != null ? ia.Sum / 240.0 : 0.0, k.Value.N, k.Value.FirstMorphN));
            }
            System.IO.Directory.CreateDirectory("Logs");
            File.WriteAllText("Logs/C20_perf_" + tag + ".txt", sb.ToString());
            Debug.Log("[C20-PERF] " + sb);
        }

        private static void Accumulate(int frameIndex, System.Collections.Generic.Dictionary<string, Agg> into, bool onlyWide, bool first = false)
        {
            if (frameIndex < 0) return;
            using (var fd = UnityEditorInternal.ProfilerDriver.GetRawFrameDataView(frameIndex, 0))
            {
                if (fd == null || !fd.valid) return;
                int n = fd.sampleCount;
                var childSum = new float[n];
                for (int i = 0; i < n; i++)
                {
                    int cnt = fd.GetSampleChildrenCount(i);   // samples are depth-first: i+1 is the first child, then skip each child's subtree
                    int ch = i + 1, end = i + cnt;
                    while (ch <= end) { childSum[i] += fd.GetSampleTimeMs(ch); ch += fd.GetSampleChildrenCount(ch) + 1; }
                }
                var perName = new System.Collections.Generic.Dictionary<string, float>();
                for (int i = 0; i < n; i++)
                {
                    float self = fd.GetSampleTimeMs(i) - childSum[i];
                    if (self < 0.02f) continue;
                    string nm = fd.GetSampleName(i);
                    perName.TryGetValue(nm, out float cur); perName[nm] = cur + self;
                }
                foreach (var kv in perName)
                {
                    if (!into.TryGetValue(kv.Key, out var a)) into[kv.Key] = a = new Agg();
                    a.Sum += kv.Value; a.N++; if (kv.Value > a.Max) a.Max = kv.Value; if (first) a.FirstMorphN++;
                }
            }
        }
#endif

        private static void SetAO(bool on)
        {
            var rp = (UniversalRenderPipelineAsset)GraphicsSettings.currentRenderPipeline;
            var f = typeof(UniversalRenderPipelineAsset).GetField("m_RendererDataList", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            var list = (ScriptableRendererData[])f.GetValue(rp);
            foreach (var rd in list) if (rd != null) foreach (var feat in rd.rendererFeatures) if (feat != null && feat.GetType().Name.Contains("AmbientOcclusion")) feat.SetActive(on);
        }
    }
}
