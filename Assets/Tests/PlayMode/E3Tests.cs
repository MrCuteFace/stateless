using System.Collections;
using System.IO;
using NUnit.Framework;
using Stateless.Player;
using Stateless.World;
using UnityEngine;
using UnityEngine.TestTools;

namespace Stateless.Tests
{
    /// <summary>E3 evidence (all Explicit). Run with --include-explicit true --filter E3_. Output: Screenshots/Final/E3 (after images).</summary>
    public class E3Tests
    {
        const string Dir = "Screenshots/Final/E3";
        [UnityTearDown]
        public IEnumerator RestoreScene() { Time.captureDeltaTime = 0f; Time.timeScale = 1f; Stateless.Cameras.FollowCamera.GlideEnabled = true; yield return SceneIsolation.RestoreEmpty(); }
        private static IEnumerator Wait(float s) { yield return new WaitForSeconds(s); }

        [UnityTest, Explicit("Screenshots only"), Timeout(900000)]
        public IEnumerator E3_Lever()
        {
            Time.timeScale = 1f;
            yield return SceneIsolation.LoadWingA();
            var r = ChamberRig.FromScene();
            Directory.CreateDirectory(Dir);
            r.Mgr.SetCurrent(2);
            r.SM.ForceSwitch(MatterState.Gas);
            r.Motor.Teleport(r.W(2, 3.6f, 2.9f, -10.75f));
            yield return Wait(3.0f);
            yield return new WaitForEndOfFrame();
            var tex = ScreenCapture.CaptureScreenshotAsTexture();
            File.WriteAllBytes(Dir + "/1_c3_lever_after.png", tex.EncodeToPNG());
            Object.Destroy(tex);
            // lever in the pulled state with the player (Solid) nearby, to see the knob
            r.SM.ForceSwitch(MatterState.Solid);
            r.Motor.Teleport(r.W(2, 2.2f, 0f, -9.2f));
            yield return Wait(2.5f);
            yield return new WaitForEndOfFrame();
            tex = ScreenCapture.CaptureScreenshotAsTexture();
            File.WriteAllBytes(Dir + "/1_c3_lever_solid_after.png", tex.EncodeToPNG());
            Object.Destroy(tex);
        }

        [UnityTest, Explicit("Screenshots only"), Timeout(900000)]
        public IEnumerator E3_Glide()
        {
            Time.timeScale = 1f;
            yield return SceneIsolation.LoadWingA();
            var r = ChamberRig.FromScene();
            yield return Wait(1.5f);
            yield return E2Tests.GlideStrip(r, 2, "2_glide_c3_after", Dir);
            yield return E2Tests.GlideStrip(r, 4, "2_glide_c5_after", Dir);
        }

        [UnityTest, Explicit("Strips only"), Timeout(900000)]
        public IEnumerator E3_Strips()
        {
            var S = MatterState.Solid; var G = MatterState.Gas; var L = MatterState.Liquid;
            yield return FrameStrip.MorphStrip("E3", S, G);
            yield return FrameStrip.MorphStrip("E3", G, S);
            yield return FrameStrip.MorphStrip("E3", L, S);
            yield return FrameStrip.ReformStrip("E3", S);
            yield return FrameStrip.DeathStrip("E3", S);
        }
    }
}
