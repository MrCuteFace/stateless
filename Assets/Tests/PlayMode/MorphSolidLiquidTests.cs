using System.Collections;
using NUnit.Framework;
using Stateless.FX;
using Stateless.Player;
using UnityEngine;
using UnityEngine.TestTools;

namespace Stateless.Tests
{
    /// <summary>C09: morph particles, dome mesh, Solid &lt;-&gt; Liquid strips (explicit: --include-explicit true --filter Strip_C09). Output Screenshots/Character/C09.</summary>
    public class MorphSolidLiquidTests
    {
        private const string Ticket = "C09";

        [UnityTearDown]
        public IEnumerator RestoreScene()
        {
            Time.captureDeltaTime = 0f;
            yield return SceneIsolation.RestoreEmpty();
        }

        [UnityTest]
        public IEnumerator PlayerHasSevenWorldSpaceMorphSystems()
        {
            StripStage st = null;
            yield return FrameStrip.Stage(s => st = s);
            var mp = st.Player.GetComponentInChildren<MorphParticles>(true);
            Assert.IsNotNull(mp, "MorphParticles");
            Assert.AreEqual(7, MorphParticles.Ids.Length);
            foreach (var id in MorphParticles.Ids)
            {
                var ps = mp.System(id);
                Assert.IsNotNull(ps, id);
                Assert.AreEqual(ParticleSystemSimulationSpace.World, ps.main.simulationSpace, id);
                Assert.LessOrEqual(ps.main.maxParticles, 60, id);
            }
            mp.Emit("Droplets", 10, Color.cyan);
            Assert.Greater(mp.System("Droplets").particleCount, 0);
        }

        [UnityTest]
        public IEnumerator BlobUsesSmoothDomeWithSameBounds()
        {
            StripStage st = null;
            yield return FrameStrip.Stage(s => st = s);
            var mf = st.Player.transform.Find("Visual_Liquid/Blob").GetComponent<MeshFilter>();
            Assert.AreEqual("LiquidDome", mf.sharedMesh.name);
            var b = mf.sharedMesh.bounds;
            Assert.AreEqual(0.9f, b.size.x, 0.01f); Assert.AreEqual(0.28f, b.size.y, 0.01f); Assert.AreEqual(0f, b.min.y, 0.01f);
        }

        [UnityTest]
        public IEnumerator SplatCellHasRingAndDroplets()
        {
            StripStage st = null;
            yield return FrameStrip.Stage(s => st = s);
            var morph = st.Player.GetComponent<PlayerMorph>();
            var mp = st.Player.GetComponentInChildren<MorphParticles>(true);
            st.SM.TrySwitch(MatterState.Liquid);
            float t = 0f; int maxDrops = 0;
            while (t < 0.3f) { yield return null; t += Time.deltaTime; maxDrops = Mathf.Max(maxDrops, mp.System("SplatDrops").particleCount); }
            Assert.Greater(maxDrops, 5, "splat drops emitted");
        }

        private static Camera BlobCam(StripStage st, float yaw, float pitch, float dist, float fov)
        {
            var cam = FrameStrip.ThreeQuarterCam(st.Player.transform, yaw, pitch, dist, fov);
            Vector3 dir = Quaternion.AngleAxis(yaw, Vector3.up) * FrameStrip.Facing(st.Player.transform);
            Vector3 offset = (dir * Mathf.Cos(pitch * Mathf.Deg2Rad) + Vector3.up * Mathf.Sin(pitch * Mathf.Deg2Rad)) * dist;
            Transform pl = st.Player.transform;
            cam.GetComponent<FrameStripFollow>().Follow = () =>
            {
                Vector3 target = pl.position + Vector3.up * 0.15f;
                cam.transform.position = target + offset;
                cam.transform.rotation = Quaternion.LookRotation(target - cam.transform.position);
            };
            cam.GetComponent<FrameStripFollow>().Follow();
            return cam;
        }

        [UnityTest, Explicit("Shots only")] public IEnumerator Strip_C09_Morph_SolidToLiquid() { yield return FrameStrip.MorphStrip(Ticket, MatterState.Solid, MatterState.Liquid); }
        [UnityTest, Explicit("Shots only")] public IEnumerator Strip_C09_Morph_LiquidToSolid() { yield return FrameStrip.MorphStrip(Ticket, MatterState.Liquid, MatterState.Solid); }
        [UnityTest, Explicit("Shots only")] public IEnumerator Strip_C09_Gameplay_SolidToLiquid() { yield return FrameStrip.MorphStripGameplay(Ticket, MatterState.Solid, MatterState.Liquid); }
        [UnityTest, Explicit("Shots only")] public IEnumerator Strip_C09_Gameplay_LiquidToSolid() { yield return FrameStrip.MorphStripGameplay(Ticket, MatterState.Liquid, MatterState.Solid); }
        [UnityTest, Explicit("Shots only")] public IEnumerator Strip_C09_Interrupt_SolidLiquidSolid_150() { yield return FrameStrip.InterruptStrip(Ticket, MatterState.Solid, MatterState.Liquid, MatterState.Solid, 150); }

        [UnityTest, Explicit("Shots only")]
        public IEnumerator Strip_C09_DomeClose()
        {
            StripStage st = null;
            yield return FrameStrip.Stage(s => st = s);
            Time.captureDeltaTime = 1f / 60f;
            Camera cam = null;
            try
            {
                st.SM.ForceSwitch(MatterState.Liquid);
                st.Motor.Teleport(new Vector3(0f, 0.1f, -2f));
                for (int i = 0; i < 90; i++) yield return null;
                cam = BlobCam(st, 35f, 25f, 2.2f, 30f);
                yield return FrameStrip.Capture(Ticket, "IdleClose_Liquid", cam, 6, 30, 480, 360, 3);
            }
            finally { Time.captureDeltaTime = 0f; if (cam != null) Object.Destroy(cam.gameObject); }
        }
    }
}
