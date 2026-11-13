using System.Collections;
using NUnit.Framework;
using Stateless.World;
using UnityEngine;
using UnityEngine.TestTools;

namespace Stateless.Tests
{
    /// <summary>T35 / PLAN 8.3: the real Wing_A scene, all five chamber scripts back to back, no teleports, real time.</summary>
    public class WingAPlaythroughTests
    {
        [UnityTearDown]
        public IEnumerator RestoreScene() { yield return SceneIsolation.RestoreEmpty(); }

        [UnityTest, Timeout(600000)]
        public IEnumerator WingA_FullPlaythrough()
        {
            Time.timeScale = 1f;
            yield return SceneIsolation.LoadWingA();
            var rig = ChamberRig.FromScene();
            var exit = Object.FindFirstObjectByType<LevelExit>();
            Assert.IsNotNull(exit, "LevelExit missing from Wing_A");
            Assert.IsFalse(exit.Escaped);
            Assert.AreEqual(0, rig.Mgr.CurrentIndex);

            int errors = 0;
            Application.LogCallback onLog = (msg, st, type) => { if (type == LogType.Error || type == LogType.Exception || type == LogType.Assert) errors++; };
            Application.logMessageReceived += onLog;
            float t0 = Time.time;
            yield return Routes.C1(rig);
            yield return Routes.C2(rig);
            yield return Routes.C3(rig);
            yield return Routes.C4(rig);
            yield return Routes.C5(rig);
            yield return Routes.ToLevelExit(rig);
            yield return rig.Bot.WaitFor(() => exit.Escaped, 3f, "LevelExit reached");

            float elapsed = Time.time - t0;
            Debug.Log("[T35] playthrough game time " + elapsed.ToString("F1") + " s");
            Assert.IsTrue(exit.Escaped, "LevelExit not reached");
            Assert.Less(elapsed, 240f, "playthrough took too long");
            Application.logMessageReceived -= onLog;
            Assert.AreEqual(0, errors, "error logs during the playthrough");
        }
    }
}
