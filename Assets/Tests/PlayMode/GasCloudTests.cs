using System.Collections;
using NUnit.Framework;
using Stateless.FX;
using Stateless.Player;
using UnityEngine;
using UnityEngine.TestTools;

namespace Stateless.Tests
{
    /// <summary>C13: the Gas cloud rebuild (CHARACTER_PLAN 2.5). Strips: explicit Strip_C13_* tests in CharacterStripTests.</summary>
    public class GasCloudTests
    {
        private TestRoom _room;

        [TearDown]
        public void TearDown()
        {
            if (_room != null) _room.Destroy();
            _room = null;
        }

        private static int Alive(GameObject visual)
        {
            int n = 0;
            foreach (var ps in visual.GetComponentsInChildren<ParticleSystem>(true)) n += ps.particleCount;
            return n;
        }

        [UnityTest]
        public IEnumerator Hierarchy_Is_Cloud_Pivot_Without_Puffs()
        {
            _room = TestRooms.CreateWithPrefabPlayer(30f);
            yield return null;
            var gas = _room.Player.transform.Find("Visual_Gas");
            Assert.IsNotNull(gas);
            var cloud = gas.Find("Cloud");
            Assert.IsNotNull(cloud, "Cloud pivot missing");
            foreach (var n in new[] { "Body", "Wisps", "Core", "Motes", "CoreLight" })
                Assert.IsNotNull(cloud.Find(n), n + " missing under Cloud");
            Assert.AreEqual(1, gas.childCount, "Visual_Gas must only hold the Cloud pivot");
            Assert.AreEqual(0, gas.GetComponentsInChildren<MeshFilter>(true).Length - 1, "puff meshes still present (only the Core quad may have a mesh)");
            Assert.IsNull(gas.GetComponent("GasPuffVisual"), "GasPuffVisual should be gone");
            Assert.IsNotNull(gas.GetComponent<GasCloudVisual>());
            Assert.AreEqual(1f, gas.localScale.x, 1e-4f, "radius goes on the Cloud pivot, not on Visual_Gas");
        }

        [UnityTest]
        public IEnumerator Flying_Keeps_Particle_Budget()
        {
            _room = TestRooms.CreateWithPrefabPlayer(40f);
            yield return new WaitForSeconds(0.3f);
            var bot = new PlayerBot(_room.Player);
            yield return bot.Switch(MatterState.Gas);
            var gas = _room.Player.transform.Find("Visual_Gas").gameObject;
            int max = 0;
            float end = Time.time + 3f;
            _room.Player.GetComponent<PlayerMotor>().SetInputOverride(new Vector2(1f, 0f), true);
            while (Time.time < end) { max = Mathf.Max(max, Alive(gas)); yield return null; }
            _room.Player.GetComponent<PlayerMotor>().ClearInputOverride();
            Debug.Log("[C13] max alive while flying = " + max);
            Assert.LessOrEqual(max, 90, "particle budget");
            Assert.Greater(max, 20, "cloud looks empty");
        }

        [UnityTest]
        public IEnumerator Density_Zero_Leaves_No_Particles()
        {
            _room = TestRooms.CreateWithPrefabPlayer(30f);
            yield return new WaitForSeconds(0.3f);
            var bot = new PlayerBot(_room.Player);
            yield return bot.Switch(MatterState.Gas);
            yield return new WaitForSeconds(0.5f);
            var gas = _room.Player.transform.Find("Visual_Gas");
            Assert.Greater(Alive(gas.gameObject), 10, "no cloud before the test");
            // PlayerMorph is idle at rest, so its next Apply is the finished-morph one; stop it from overwriting the pose
            var morph = _room.Player.GetComponent<PlayerMorph>();
            if (morph != null) morph.enabled = false;
            var visual = gas.GetComponent<GasCloudVisual>();
            var pose = new CloudPose { presence = 1f, density = 0f, radius = 1f, swirl = 1f, core = 0f, tint = Color.white };
            visual.Apply(pose);
            yield return new WaitForSeconds(1.7f);
            Assert.AreEqual(0, Alive(gas.gameObject), "particles left after 1.6 s with density 0");
        }
    }
}
namespace Stateless.Tests
{
    public class GasCloudDiag
    {
        [UnityTest, Explicit("diag")]
        public IEnumerator Diag_C13_Positions()
        {
            var room = TestRooms.CreateWithPrefabPlayer(30f);
            yield return new WaitForSeconds(0.3f);
            var bot = new PlayerBot(room.Player);
            yield return bot.Switch(MatterState.Gas);
            yield return new WaitForSeconds(2f);
            var gas = room.Player.transform.Find("Visual_Gas");
            foreach (var n in new[] { "Body", "Wisps", "Motes" })
            {
                var ps = gas.Find("Cloud/" + n).GetComponent<ParticleSystem>();
                var arr = new ParticleSystem.Particle[100];
                int c = ps.GetParticles(arr);
                Vector3 mean = Vector3.zero, mn = Vector3.one * 9e9f, mx = -mn;
                for (int i = 0; i < c; i++) { mean += arr[i].position; mn = Vector3.Min(mn, arr[i].position); mx = Vector3.Max(mx, arr[i].position); }
                if (c > 0) mean /= c;
                Debug.Log($"[C13diag] {n} count={c} mean={mean} min={mn} max={mx} space={ps.main.simulationSpace}");
            }
            Debug.Log($"[C13diag] player={room.Player.transform.position} cloud={gas.Find("Cloud").position} scale={gas.Find("Cloud").localScale} core={gas.Find("Cloud/Core").position}");
            room.Destroy();
        }

        [UnityTest, Explicit("diag")]
        public IEnumerator Diag_C13_CoreOnly()
        {
            StripStage st = null;
            yield return FrameStrip.Stage(x => st = x, false);
            st.SM.ForceSwitch(MatterState.Gas);
            st.Motor.Teleport(new Vector3(0f, 0.1f, -2f));
            for (int i = 0; i < 90; i++) yield return null;
            var gas = st.Player.transform.Find("Visual_Gas/Cloud");
            foreach (var n in new[] { "Body", "Wisps", "Motes" }) gas.Find(n).gameObject.SetActive(false);
            var cam = FrameStrip.GameplayCam(st.Player.transform);
            var anchor = new GameObject("a"); anchor.transform.SetParent(st.Player.transform, false); anchor.transform.localPosition = new Vector3(0, 0.8f, 0);
            yield return FrameStrip.Capture("C13", "Diag_CoreOnly", cam, 6, 30, 320, 320, 3, anchor.transform);
            var cr = gas.Find("Core").GetComponent<MeshRenderer>();
            Debug.Log("[C13diag] core enabled=" + cr.enabled + " queue=" + cr.sharedMaterial.renderQueue + " scale=" + gas.Find("Core").lossyScale);
            Object.Destroy(cam.gameObject); Object.Destroy(anchor);
        }
    }
}
