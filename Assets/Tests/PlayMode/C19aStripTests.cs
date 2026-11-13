using System.Collections;
using NUnit.Framework;
using Stateless.Player;
using UnityEngine;
using UnityEngine.TestTools;

namespace Stateless.Tests
{
    /// <summary>
    /// C19a polish strips. Explicit. Run: --include-explicit true --filter Strip_C19a_Before (or _After).
    /// Output Screenshots/Character/C19a/before|after/&lt;Name&gt;.png (renamed to &lt;id&gt;_before|after.png by hand after the run).
    /// </summary>
    public class C19aStripTests
    {
        [UnityTearDown]
        public IEnumerator RestoreScene() { Time.captureDeltaTime = 0f; yield return SceneIsolation.RestoreEmpty(); }

        private static IEnumerator All(string t)
        {
            yield return FrameStrip.DeathStrip(t, MatterState.Solid);
            yield return FrameStrip.ReformStrip(t);
            yield return FrameStrip.MorphStrip(t, MatterState.Gas, MatterState.Solid);
            yield return FrameStrip.MorphStrip(t, MatterState.Solid, MatterState.Gas);
            yield return FrameStrip.MorphStrip(t, MatterState.Liquid, MatterState.Solid);
            yield return FrameStrip.MorphStrip(t, MatterState.Gas, MatterState.Liquid);
            yield return FrameStrip.MorphStripGameplay(t, MatterState.Gas, MatterState.Liquid);
            yield return FrameStrip.MorphStripGameplay(t, MatterState.Gas, MatterState.Solid);
            yield return FrameStrip.IdleStrip(t, MatterState.Gas);
            yield return FrameStrip.IdleCloseStrip(t, MatterState.Gas);
            yield return FrameStrip.IdleStripGameplay(t, MatterState.Gas);
            yield return FrameStrip.IdleStripGameplay(t, MatterState.Solid);
            yield return FrameStrip.ExpressionSheet(t, MatterState.Gas);
            yield return FrameStrip.ExpressionSheet(t, MatterState.Liquid);
            yield return FrameStrip.FidgetStrip(t);
            yield return FrameStrip.PickupStrip(t);
            yield return FrameStrip.ShadowStill(t, "Shadow_Solid", MatterState.Solid, new Vector3(0f, 0.1f, -2f));
        }

        [UnityTest, Explicit("Strips only")] public IEnumerator Strip_C19a_Before() { yield return All("C19a/before"); }
        [UnityTest, Explicit("Strips only")] public IEnumerator Strip_C19a_After() { yield return All("C19a/after"); }
    }
}
