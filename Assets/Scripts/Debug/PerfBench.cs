using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Stateless.Player;
using UnityEngine;

namespace Stateless
{
    /// <summary>
    /// In-build performance bench (ticket B1). Does nothing unless the player is launched with <c>-perfbench</c>
    /// (or <c>-screenshot</c> for the smoke screenshot alone). Flags: <c>-novisuals</c> disables the player visuals
    /// (as in C19b), <c>-screenshotpath file</c> overrides where the 4 s screenshot goes.
    /// Never active in the Editor or in tests (the Editor command line has no such flag).
    /// </summary>
    public static class PerfBench
    {
        private const float StartDelay = 3f, IdleSeconds = 5f, SettleSeconds = 1f, MorphInterval = 0.42f, ShotDelay = 4f;
        private const int MorphCount = 20;

        private static readonly string[] VisualTypes =
        {
            "PlayerMorph", "RobotFormVisual", "LiquidVisual", "GasCloudVisual", "PlayerEyes", "SolidVisualController",
            "StateTransitionFx", "PlayerGroundShadow", "MorphParticles", "PushAssist",
        };

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Boot()
        {
            if (Application.isEditor) return;
            var args = Environment.GetCommandLineArgs();
            bool bench = args.Contains("-perfbench"), shot = bench || args.Contains("-screenshot");
            if (!shot) return;
            var go = new GameObject("PerfBench");
            UnityEngine.Object.DontDestroyOnLoad(go);
            var runner = go.AddComponent<Runner>();
            runner.Run(args, bench);
        }

        private sealed class Runner : MonoBehaviour
        {
            private readonly StringBuilder _log = new StringBuilder();

            public void Run(string[] args, bool bench)
            {
                StartCoroutine(Shot(args));
                if (bench) StartCoroutine(Bench(args));
            }

            private void L(string s) { _log.AppendLine(s); Debug.Log("[PerfBench] " + s); }

            private IEnumerator Shot(string[] args)
            {
                yield return new WaitForSecondsRealtime(ShotDelay);
                int i = Array.IndexOf(args, "-screenshotpath");
                string path = i >= 0 && i + 1 < args.Length ? args[i + 1] : Path.Combine(Application.persistentDataPath, "build_c1.png");
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                ScreenCapture.CaptureScreenshot(path);
                Debug.Log("[PerfBench] screenshot -> " + path);
            }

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

            private static float Pct(List<float> sorted, float p)
            {
                if (sorted.Count == 0) return 0f;
                int k = Mathf.Clamp(Mathf.CeilToInt(p * sorted.Count) - 1, 0, sorted.Count - 1);
                return sorted[k];
            }

            private IEnumerator Bench(string[] args)
            {
                QualitySettings.vSyncCount = 0;
                Application.targetFrameRate = -1;
                bool noVisuals = args.Contains("-novisuals");
                L("start: " + Application.productName + " unity " + Application.unityVersion + " gfx " + SystemInfo.graphicsDeviceName + " " + Screen.width + "x" + Screen.height + " novisuals=" + noVisuals);
                yield return new WaitForSecondsRealtime(StartDelay);

                var sm = UnityEngine.Object.FindFirstObjectByType<PlayerStateMachine>();
                if (sm == null) { L("ERROR: no PlayerStateMachine in scene"); Finish(); yield break; }
                if (noVisuals) SetVisuals(sm.gameObject, false);

                void Switch(MatterState s)
                {
                    sm.TrySwitch(s);
                    if (sm.CurrentState != s) { L("TrySwitch(" + s + ") refused, using ForceSwitch"); sm.ForceSwitch(s); }
                }

                var idle = new Dictionary<MatterState, float>();
                foreach (var s in new[] { MatterState.Solid, MatterState.Liquid, MatterState.Gas })
                {
                    Switch(s);
                    yield return new WaitForSecondsRealtime(SettleSeconds);
                    float t = 0f; int n = 0; float worst = 0f;
                    while (t < IdleSeconds)
                    {
                        yield return null;
                        float dt = Time.unscaledDeltaTime; t += dt; n++; worst = Mathf.Max(worst, dt);
                    }
                    idle[s] = t / n * 1000f;
                    L("idle " + s + ": mean " + idle[s].ToString("F3") + " ms (" + (1000f / idle[s]).ToString("F0") + " fps) over " + n + " frames, worst " + (worst * 1000f).ToString("F2") + " ms");
                }
                float idleMean = idle.Values.Average();
                L("idle mean (all states): " + idleMean.ToString("F3") + " ms");

                Switch(MatterState.Solid);
                yield return new WaitForSecondsRealtime(SettleSeconds);
                var all = new List<float>();
                var first = new List<float>();
                int gc0 = GC.CollectionCount(0);
                var order = new[] { MatterState.Liquid, MatterState.Gas, MatterState.Solid };
                for (int m = 0; m < MorphCount; m++)
                {
                    float start = Time.unscaledTime;
                    // the switch cost lands in the next frame's delta, which is recorded in this morph's bucket
                    Switch(order[m % 3]);
                    while (Time.unscaledTime - start < MorphInterval)
                    {
                        yield return null;
                        float dt = Time.unscaledDeltaTime * 1000f;
                        all.Add(dt);
                        if (m == 0) first.Add(dt);
                    }
                }
                int gcs = GC.CollectionCount(0) - gc0;
                var sorted = all.OrderBy(x => x).ToList();
                float mean = all.Average(), p95 = Pct(sorted, 0.95f), worstAll = sorted[sorted.Count - 1];
                float worstFirst = first.Count > 0 ? first.Max() : 0f;
                var rest = all.Skip(first.Count).ToList();
                float worstRest = rest.Count > 0 ? rest.Max() : 0f;
                L("morphs: " + MorphCount + " x " + MorphInterval + "s, " + all.Count + " frames, gen0 GCs " + gcs);
                L("morph frame mean " + mean.ToString("F3") + " ms  p95 " + p95.ToString("F3") + " ms  worst " + worstAll.ToString("F3") + " ms");
                L("first morph worst " + worstFirst.ToString("F3") + " ms; worst of morphs 2.." + MorphCount + " " + worstRest.ToString("F3") + " ms");
                L("worst - idle mean = " + (worstAll - idleMean).ToString("F3") + " ms; worst(2..N) - idle mean = " + (worstRest - idleMean).ToString("F3") + " ms (budget <= 2.0)");
                L("morph mean - idle mean = " + (mean - idleMean).ToString("F3") + " ms");
                Finish();
            }

            private void Finish()
            {
                try
                {
                    string path = Path.Combine(Application.persistentDataPath, "perfbench.txt");
                    File.WriteAllText(path, _log.ToString());
                    Debug.Log("[PerfBench] wrote " + path);
                }
                catch (Exception e) { Debug.LogError("[PerfBench] write failed: " + e); }
                Application.Quit();
            }
        }
    }
}
