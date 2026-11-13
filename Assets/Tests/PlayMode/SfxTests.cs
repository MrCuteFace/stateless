using NUnit.Framework;
using Stateless.FX;
using UnityEngine;

namespace Stateless.Tests
{
    /// <summary>T31: procedural sound.</summary>
    public class SfxTests
    {
        [Test]
        public void Sfx_All_Ids_Resolve()
        {
            foreach (var id in SfxPlayer.Ids)
            {
                var clip = SfxPlayer.GetClip(id);
                Assert.IsNotNull(clip, id);
                Assert.Greater(clip.length, 0.05f, id);
                var data = new float[clip.samples];
                clip.GetData(data, 0);
                float peak = 0f; foreach (var s in data) peak = Mathf.Max(peak, Mathf.Abs(s));
                Assert.Greater(peak, 0.01f, id);
                Assert.LessOrEqual(peak, 1f, id);
                if (id == "fan_loop") continue; // seamless loop: periodic by construction, no edge fades
                Assert.AreEqual(0f, data[0], 0.02f, id + " starts clean");
                Assert.AreEqual(0f, data[data.Length - 1], 0.02f, id + " ends clean");
            }
        }

        [Test]
        public void Sfx_Unknown_Id_Warns_And_Returns_Null()
        {
            UnityEngine.TestTools.LogAssert.Expect(LogType.Warning, new System.Text.RegularExpressions.Regex("clip not found"));
            Assert.IsNull(SfxPlayer.GetClip("nope"));
        }
    }
}
