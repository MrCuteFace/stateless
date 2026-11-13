using System.Collections;
using NUnit.Framework;
using Stateless.FX;
using Stateless.Player;
using UnityEngine;
using UnityEngine.TestTools;

namespace Stateless.Tests
{
    /// <summary>
    /// C08: Stateless/LiquidBlob + LiquidVisual personality. The asserts run in the normal suite; the shot tests are explicit
    /// (--include-explicit true --filter Strip_C08). Output: Screenshots/Character/C08.
    /// </summary>
    public class LiquidBlobShaderTests
    {
        private const string Ticket = "C08";
        private TestRoom _room;

        [UnityTearDown]
        public IEnumerator RestoreScene()
        {
            Time.captureDeltaTime = 0f;
            if (_room != null) _room.Destroy();
            _room = null;
            yield return SceneIsolation.RestoreEmpty();
        }

        private static Renderer BlobRenderer(StripStage st)
        {
            return st.Player.transform.Find("Visual_Liquid/Blob").GetComponent<Renderer>();
        }

        // Three-quarter camera aimed at the blob itself (the standard strip camera aims at chest height, which crops a 0.3 m puddle).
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

        private static void SetBlobProps(StripStage st, float boil, float evap, float tintAmount)
        {
            var r = BlobRenderer(st);
            var mpb = new MaterialPropertyBlock();
            r.GetPropertyBlock(mpb);
            mpb.SetFloat("_Boil", boil);
            mpb.SetFloat("_Evap", evap);
            mpb.SetColor("_Tint", new Color(0.714f, 0.549f, 1f));
            mpb.SetFloat("_TintAmount", tintAmount);
            r.SetPropertyBlock(mpb);
        }

        [UnityTest, Explicit("Shots only")] public IEnumerator Strip_C08_Idle_Liquid() { yield return FrameStrip.IdleStrip(Ticket, MatterState.Liquid); }

        // Same timing as IdleStrip(Liquid), but the camera is aimed at the blob so it fills the cell.
        [UnityTest, Explicit("Shots only")]
        public IEnumerator Strip_C08_IdleClose_Liquid()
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

        // rest, _Boil 1, _Evap 0.5, _TintAmount 0.7 (closer camera).
        [UnityTest, Explicit("Shots only")]
        public IEnumerator Strip_C08_Props()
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
                System.Action<int> setFor = idx =>
                {
                    switch (idx)
                    {
                        case 0: SetBlobProps(st, 1f, 0f, 0f); break;
                        case 1: SetBlobProps(st, 0f, 0.5f, 0f); break;
                        case 2: SetBlobProps(st, 0f, 0f, 0.7f); break;
                    }
                };
                SetBlobProps(st, 0f, 0f, 0f);
                yield return FrameStrip.Capture(Ticket, "props", cam, 4, 2, 480, 360, 4, null, setFor);
            }
            finally { Time.captureDeltaTime = 0f; if (cam != null) Object.Destroy(cam.gameObject); }
        }

        // 6 cells 6 frames apart with a forced blorp at cell 0: bubble rises and pops, spring kick.
        [UnityTest, Explicit("Shots only")]
        public IEnumerator Strip_C08_Blorp()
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
                var lv = st.Player.GetComponentInChildren<LiquidVisual>(true);
                cam = BlobCam(st, 35f, 25f, 2.6f, 30f);
                yield return FrameStrip.Capture(Ticket, "blorp", cam, 6, 6, 480, 360, 3, null, i => { if (i == 0) lv.Blorp(); });
            }
            finally { Time.captureDeltaTime = 0f; if (cam != null) Object.Destroy(cam.gameObject); }
        }

        // Gameplay crop (1920 x 1080 gameplay camera, 320 x 320 window): still a cyan blob ~119 px wide?
        [UnityTest, Explicit("Shots only")]
        public IEnumerator Strip_C08_Gameplay_Idle_Liquid()
        {
            StripStage st = null;
            yield return FrameStrip.Stage(s => st = s, false);
            Time.captureDeltaTime = 1f / 60f;
            Camera cam = null;
            GameObject anchor = null;
            try
            {
                st.SM.ForceSwitch(MatterState.Liquid);
                st.Motor.Teleport(new Vector3(0f, 0.1f, -2f));
                for (int i = 0; i < 90; i++) yield return null;
                cam = FrameStrip.GameplayCam(st.Player.transform);
                anchor = new GameObject("StripCropAnchor");
                anchor.transform.SetParent(st.Player.transform, false);
                anchor.transform.localPosition = new Vector3(0f, 0.8f, 0f);
                yield return FrameStrip.Capture(Ticket, "Gameplay_Idle_Liquid", cam, 6, 30, 320, 320, 3, anchor.transform);
                var tex = FrameStrip.Load(FrameStrip.Last.Path);
                var sb = new System.Text.StringBuilder("[C08] blob width px per cell: ");
                for (int c = 0; c < 6; c++)
                {
                    int ox = (c % 3) * 320, oy = (1 - c / 3) * 320;
                    int minX = 9999, maxX = -1;
                    for (int y = 12; y < 320; y++)
                        for (int x = 0; x < 320; x++)
                        {
                            var p = tex.GetPixel(ox + x, oy + y);
                            if (p.b > 0.35f && p.g > 0.3f && p.r < p.g - 0.15f) { if (x < minX) minX = x; if (x > maxX) maxX = x; }
                        }
                    sb.Append(maxX < 0 ? "none " : (maxX - minX + 1) + " ");
                }
                Debug.Log(sb.ToString());
                Object.Destroy(tex);
            }
            finally { Time.captureDeltaTime = 0f; if (cam != null) Object.Destroy(cam.gameObject); if (anchor != null) Object.Destroy(anchor); }
        }

        [UnityTest, Explicit("Shots only")] public IEnumerator Strip_C08_Morph_SolidToLiquid() { yield return FrameStrip.MorphStrip(Ticket, MatterState.Solid, MatterState.Liquid); }
        [UnityTest, Explicit("Shots only")] public IEnumerator Strip_C08_Morph_LiquidToSolid() { yield return FrameStrip.MorphStrip(Ticket, MatterState.Liquid, MatterState.Solid); }
        [UnityTest, Explicit("Shots only")] public IEnumerator Strip_C08_Morph_LiquidToGas() { yield return FrameStrip.MorphStrip(Ticket, MatterState.Liquid, MatterState.Gas); }

        // ---- suite ----
        [Test]
        public void LiquidMaterialUsesBlobShader()
        {
            var mat = UnityEditor.AssetDatabase.LoadAssetAtPath<Material>("Assets/Art/Materials/M_PlayerLiquid.mat");
            Assert.IsNotNull(mat);
            Assert.AreEqual("Stateless/LiquidBlob", mat.shader.name);
            Assert.IsTrue(mat.shader.isSupported, "shader not supported (compile error?)");
            Assert.AreEqual(0.82f, mat.GetFloat("_Alpha"), 1e-4f);
            Assert.AreEqual(0.025f, mat.GetFloat("_Wobble"), 1e-4f);
            Assert.AreEqual(0, UnityEditor.ShaderUtil.GetShaderMessageCount(mat.shader), "shader messages");
        }

        [UnityTest]
        public IEnumerator BlorpEmitsBubbleKicksSpringAndAnchorsEyes()
        {
            _room = TestRooms.CreateWithPrefabPlayer(40f);
            yield return null;
            _room.StateMachine.ForceSwitch(MatterState.Liquid);
            yield return new WaitForSeconds(0.45f);   // C09: wait out the 300 ms morph in real time (30 frames can be < 300 ms)
            var lv = _room.Player.GetComponentInChildren<LiquidVisual>(true);
            Assert.IsNotNull(lv.Bubble, "Bubble particle system missing");
            int blorps = 0; lv.Blorped += () => blorps++;
            lv.Blorp();
            yield return null;
            Assert.AreEqual(1, blorps);
            Assert.AreEqual(1, lv.Bubble.particleCount, "one bubble expected");
            var a = lv.GetEyeAnchor();
            Assert.Greater(a.position.y, _room.Player.transform.position.y + 0.1f, "eye anchor should sit on the blob's upper surface");
            Assert.AreEqual(0.20f, a.spacing, 1e-4f);
            Assert.AreEqual(1.25f, a.size, 1e-4f);
            Assert.AreEqual(0.75f, a.rimAlpha, 1e-4f);
        }
    }
}
