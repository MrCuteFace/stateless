using System.Collections;
using System.IO;
using NUnit.Framework;
using Stateless.Player;
using UnityEngine;
using UnityEngine.TestTools;

namespace Stateless.Tests
{
    /// <summary>
    /// C07: Stateless/RobotMorph. The material/shader asserts run in the normal suite; the shot tests are explicit
    /// (--include-explicit true --filter Strip_C07). Output: Screenshots/Character/C07.
    /// </summary>
    public class RobotMorphShaderTests
    {
        private const string Ticket = "C07";

        [UnityTearDown]
        public IEnumerator RestoreScene()
        {
            Time.captureDeltaTime = 0f;
            yield return SceneIsolation.RestoreEmpty();
        }

        private static Renderer[] RobotRenderers(StripStage st)
        {
            return st.Player.transform.Find("Visual_Solid").GetComponentsInChildren<Renderer>(true);
        }

        private static void SetProps(StripStage st, float dissolve, float axis, float sag, float puff, Vector3 scale, float tint)
        {
            var mpb = new MaterialPropertyBlock();
            Vector3 o = st.Player.transform.position;
            foreach (var r in RobotRenderers(st))
            {
                r.GetPropertyBlock(mpb);
                mpb.SetFloat("_Dissolve", dissolve);
                mpb.SetFloat("_DissolveAxis", axis);
                mpb.SetColor("_EdgeColor", new Color(0.145f, 0.784f, 0.949f) * 4f);
                mpb.SetFloat("_EdgeWidth", 0.10f);
                mpb.SetFloat("_Sag", sag);
                mpb.SetFloat("_Puff", puff);
                mpb.SetVector("_MorphOrigin", new Vector4(o.x, o.y, o.z, 0f));
                mpb.SetFloat("_MorphHeight", 1.65f);
                mpb.SetVector("_MorphScale", new Vector4(scale.x, scale.y, scale.z, 0f));
                mpb.SetColor("_Tint", new Color(0.145f, 0.784f, 0.949f));
                mpb.SetFloat("_TintAmount", tint);
                r.SetPropertyBlock(mpb);
            }
        }

        // The chamber floor is dark blue and the shadow barely shows on it; a pale receiver quad just above the floor makes the shadow readable.
        private static void MakeShadowCatcher(Vector3 feet)
        {
            var q = GameObject.CreatePrimitive(PrimitiveType.Quad);
            Object.Destroy(q.GetComponent<Collider>());
            q.name = "C07_ShadowCatcher";
            q.transform.position = feet + new Vector3(0f, 0.01f, 0f);
            q.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
            q.transform.localScale = new Vector3(4f, 4f, 1f);
            var sh = Shader.Find("Universal Render Pipeline/Lit");
            var m = new Material(sh);
            m.SetColor("_BaseColor", new Color(0.42f, 0.44f, 0.47f));
            m.SetFloat("_Smoothness", 0.1f);
            q.GetComponent<Renderer>().sharedMaterial = m;
        }

        // 2 x 4 grid: rest, dissolve (axis -1, +1, 0), sag, puff, scale, tint.
        [UnityTest, Explicit("Shots only")]
        public IEnumerator Strip_C07_Props()
        {
            StripStage st = null;
            yield return FrameStrip.Stage(s => st = s);
            Time.captureDeltaTime = 1f / 60f;
            Camera cam = null;
            try
            {
                st.Motor.Teleport(new Vector3(0f, 0.1f, -2f));
                for (int i = 0; i < 90; i++) yield return null;
                // The key light shines along (-0.26, -0.79, -0.56): the shadow falls toward -z. A three-quarter front camera hides it behind the
                // body, so the props shots look from the robot's side (yaw 80) and a little higher.
                cam = FrameStrip.ThreeQuarterCam(st.Player.transform, 80f, 40f, 4.8f, 32f);
                MakeShadowCatcher(st.Player.transform.position);
                for (int i = 0; i < 4; i++) yield return null;
                System.Action<int> setFor = idx =>
                {
                    switch (idx)
                    {
                        case 0: SetProps(st, 0, 0, 0, 0, Vector3.one, 0); break;
                        case 1: SetProps(st, 0.5f, -1, 0, 0, Vector3.one, 0); break;
                        case 2: SetProps(st, 0.5f, 1, 0, 0, Vector3.one, 0); break;
                        case 3: SetProps(st, 0.5f, 0, 0, 0, Vector3.one, 0); break;
                        case 4: SetProps(st, 0, 0, 0.6f, 0, Vector3.one, 0); break;
                        case 5: SetProps(st, 0, 0, 0, 0.8f, Vector3.one, 0); break;
                        case 6: SetProps(st, 0, 0, 0, 0, new Vector3(1.2f, 0.7f, 1.2f), 0); break;
                        case 7: SetProps(st, 0, 0, 0, 0, Vector3.one, 0.8f); break;
                    }
                };
                setFor(0);
                yield return FrameStrip.Capture(Ticket, "props", cam, 8, 2, 480, 360, 4, null, i => setFor(i + 1));
            }
            finally { Time.captureDeltaTime = 0f; if (cam != null) Object.Destroy(cam.gameObject); }
        }

        // One rest cell (name = parity_before / parity_after) for the lighting-parity comparison.
        private static IEnumerator Parity(string name, bool noEmission = false)
        {
            StripStage st = null;
            yield return FrameStrip.Stage(s => st = s);
            Time.captureDeltaTime = 1f / 60f;
            Camera cam = null;
            try
            {
                st.Motor.Teleport(new Vector3(0f, 0.1f, -2f));
                for (int i = 0; i < 90; i++) yield return null;
                cam = FrameStrip.ThreeQuarterCam(st.Player.transform, 35f, 32f, 4.6f, 32f);
                if (noEmission) { var mp = new MaterialPropertyBlock(); foreach (var r in RobotRenderers(st)) { r.GetPropertyBlock(mp); mp.SetColor("_EmissionColor", Color.black); r.SetPropertyBlock(mp); } }
                var dbg = new MaterialPropertyBlock(); var rr = RobotRenderers(st)[0]; rr.GetPropertyBlock(dbg);
                Debug.Log("[C07] mpb empty=" + dbg.isEmpty + " dissolve=" + dbg.GetFloat("_Dissolve") + " tintAmt=" + dbg.GetFloat("_TintAmount") + " tint=" + dbg.GetColor("_Tint") + " edge=" + dbg.GetColor("_EdgeColor") + " mat=" + rr.sharedMaterial.name + "/" + rr.sharedMaterial.shader.name + " rends=" + RobotRenderers(st).Length + " ew=" + dbg.GetFloat("_EdgeWidth") + " sag=" + dbg.GetFloat("_Sag") + " puff=" + dbg.GetFloat("_Puff") + " scale=" + dbg.GetVector("_MorphScale") + " h=" + dbg.GetFloat("_MorphHeight") + " org=" + dbg.GetVector("_MorphOrigin") + " axis=" + dbg.GetFloat("_DissolveAxis") + " hasDis=" + dbg.HasFloat("_Dissolve") + " hasTint=" + dbg.HasColor("_Tint") + " hasEdge=" + dbg.HasColor("_EdgeColor"));
                yield return FrameStrip.Capture(Ticket, name, cam, 1, 1, 480, 360, 1);
            }
            finally { Time.captureDeltaTime = 0f; if (cam != null) Object.Destroy(cam.gameObject); }
        }

        [UnityTest, Explicit("Shots only")] public IEnumerator Strip_C07_ParityBefore() { yield return Parity("parity_before"); }
        [UnityTest, Explicit("Shots only")] public IEnumerator Strip_C07_ParityAfterNoEmission() { yield return Parity("parity_after_noemission", true); }
        [UnityTest, Explicit("Shots only")] public IEnumerator Strip_C07_ParityAfter() { yield return Parity("parity_after"); }

        // ---- morph strips for this ticket ----
        [UnityTest, Explicit("Shots only")] public IEnumerator Strip_C07_Morph_SolidToLiquid() { yield return FrameStrip.MorphStrip(Ticket, MatterState.Solid, MatterState.Liquid); }
        [UnityTest, Explicit("Shots only")] public IEnumerator Strip_C07_Morph_SolidToGas() { yield return FrameStrip.MorphStrip(Ticket, MatterState.Solid, MatterState.Gas); }
        [UnityTest, Explicit("Shots only")] public IEnumerator Strip_C07_Interrupt_SolidLiquidSolid_150() { yield return FrameStrip.InterruptStrip(Ticket, MatterState.Solid, MatterState.Liquid, MatterState.Solid, 150); }

        // Close-ups for seam checks: puff 0.8 and sag 0.6, front and back.
        [UnityTest, Explicit("Shots only")]
        public IEnumerator Strip_C07_SeamCloseups()
        {
            StripStage st = null;
            yield return FrameStrip.Stage(s => st = s);
            Time.captureDeltaTime = 1f / 60f;
            Camera cam = null;
            try
            {
                st.Motor.Teleport(new Vector3(0f, 0.1f, -2f));
                for (int i = 0; i < 90; i++) yield return null;
                cam = FrameStrip.ThreeQuarterCam(st.Player.transform, 35f, 15f, 2.6f, 32f);
                SetProps(st, 0, 0, 0, 0.8f, Vector3.one, 0);
                yield return FrameStrip.Capture(Ticket, "seams_puff08", cam, 1, 1, 640, 480, 1);
                SetProps(st, 0, 0, 0.6f, 0, Vector3.one, 0);
                yield return FrameStrip.Capture(Ticket, "seams_sag06", cam, 1, 1, 640, 480, 1);
            }
            finally { Time.captureDeltaTime = 0f; if (cam != null) Object.Destroy(cam.gameObject); }
        }

        [UnityTest, Explicit("Shots only")] public IEnumerator Strip_C07_Morph_LiquidToSolid() { yield return FrameStrip.MorphStrip(Ticket, MatterState.Liquid, MatterState.Solid); }
        [UnityTest, Explicit("Shots only")] public IEnumerator Strip_C07_Morph_GasToSolid() { yield return FrameStrip.MorphStrip(Ticket, MatterState.Gas, MatterState.Solid); }

        [UnityTest, Explicit("Shots only")]
        public IEnumerator Diag_C07_GasRise()
        {
            StripStage st = null;
            yield return FrameStrip.Stage(s => st = s);
            Time.captureDeltaTime = 1f / 60f;
            st.Motor.Teleport(new Vector3(0f, 0.1f, -2f));
            for (int i = 0; i < 90; i++) yield return null;
            var vs = st.Player.transform.Find("Visual_Solid");
            var sb = new System.Text.StringBuilder("[C07diag] ");
            st.SM.TrySwitch(MatterState.Gas);
            for (int i = 0; i < 22; i++) { yield return null; sb.Append(i + ":p" + st.Player.transform.position.y.ToString("F2") + "/v" + vs.position.y.ToString("F2") + "/lp" + vs.localPosition.y.ToString("F2") + " "); }
            Debug.Log(sb.ToString());
            Time.captureDeltaTime = 0f;
        }

        // ---- suite: the shader is assigned, resolves, and stays SRP-Batcher compatible ----
        [Test]
        public void RobotMaterialUsesMorphShader()
        {
            var mat = UnityEditor.AssetDatabase.LoadAssetAtPath<Material>("Assets/Art/Materials/M_Robot.mat");
            Assert.IsNotNull(mat);
            Assert.AreEqual("Stateless/RobotMorph", mat.shader.name);
            Assert.IsTrue(mat.shader.isSupported, "shader not supported (compile error?)");
            Assert.AreEqual(1.65f, mat.GetFloat("_MorphHeight"), 1e-4f);
            Assert.AreEqual(0.15f, mat.GetColor("_EmissionColor").r, 1e-3f);
        }
    }
}
