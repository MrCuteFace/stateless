using System.Collections;
using NUnit.Framework;
using Stateless.Cameras;
using Stateless.FX;
using Stateless.Player;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;

namespace Stateless.Tests
{
    public class FxTests
    {
        private TestRoom _room;

        [TearDown]
        public void TearDown()
        {
            if (_room != null) _room.Destroy();
            _room = null;
        }

        [UnityTest]
        public IEnumerator TransitionFx_Fires_Burst_On_Switch()
        {
            _room = TestRooms.CreateWithPrefabPlayer(30f);
            yield return new WaitForSeconds(0.4f);
            var fx = _room.Player.GetComponent<StateTransitionFx>();
            Assert.IsNotNull(fx, "StateTransitionFx missing on Player prefab");
            var ps = _room.Player.transform.Find("FX").GetComponent<ParticleSystem>();
            Assert.IsNotNull(ps);
            Assert.AreEqual(0, ps.particleCount);

            _room.StateMachine.TrySwitch(MatterState.Liquid);
            // C05: bursts and the ring are events of the morph track (droplets at 60 ms, splat ring at 200 ms), not instant.
            yield return new WaitForSeconds(0.25f);
            // C09: morph bursts live in the MorphParticles systems (FX/Morph); the shared FX system only keeps the legacy fallback.
            var mp = _room.Player.GetComponentInChildren<MorphParticles>(true);
            Assert.Greater(ps.particleCount + mp.AliveCount, 0, "no particles during the Solid -> Liquid morph");
            var ring = GameObject.Find("FX_Ring");
            Assert.IsNotNull(ring);
            Assert.IsTrue(ring.GetComponent<MeshRenderer>().enabled, "ring not visible");

            yield return new WaitForSeconds(0.3f);
            var vis = _room.Player.transform.Find("Visual_Liquid");
            Assert.AreEqual(1f, vis.localScale.x, 0.01f);
            Assert.AreEqual(1f, vis.localScale.y, 0.01f);

            _room.StateMachine.TrySwitch(MatterState.Gas);
            yield return new WaitForSeconds(0.4f);
            Assert.AreEqual(1f, _room.Player.transform.Find("Visual_Gas").localScale.x, 0.01f);
        }

        [UnityTest]
        public IEnumerator TransitionFx_Forced_Shift_Pulses_Vignette()
        {
            _room = TestRooms.CreateWithPrefabPlayer(30f);
            yield return new WaitForSeconds(0.3f);
            _room.StateMachine.TrySwitch(MatterState.Liquid);
            yield return new WaitForSeconds(0.4f);
            _room.StateMachine.ForceSwitch(MatterState.Gas);
            yield return new WaitForSeconds(0.3f);
            // No volume in the test room: must not throw and must still emit the boil bubbles / steam.
            var ps = _room.Player.transform.Find("FX").GetComponent<ParticleSystem>();
            var mp = _room.Player.GetComponentInChildren<MorphParticles>(true);   // C09: morph steam/bubbles live here
            Assert.Greater(ps.particleCount + mp.AliveCount, 0);
        }

        [UnityTest, Explicit("Screenshots only")]
        public IEnumerator Capture_T29()
        {
            yield return UnityEditor.SceneManagement.EditorSceneManager.LoadSceneAsyncInPlayMode("Assets/Scenes/Wing_A.unity",
                new UnityEngine.SceneManagement.LoadSceneParameters(UnityEngine.SceneManagement.LoadSceneMode.Single));
            yield return new WaitForSeconds(1.5f);
            var player = GameObject.Find("Player");
            var sm = player.GetComponent<PlayerStateMachine>();
            var cam = Camera.main;

            // Solid -> Liquid, ~0.08 s in
            sm.TrySwitch(MatterState.Liquid);
            yield return WaitSeconds(0.08f);
            yield return new WaitForEndOfFrame();
            Shot(cam, "T29_shift_burst");   // real Wing_A, real FollowCamera
            yield return new WaitForSeconds(1.0f);

            // Liquid -> Gas, ~0.08 s in
            sm.TrySwitch(MatterState.Gas);
            yield return WaitSeconds(0.08f);
            yield return new WaitForEndOfFrame();
            Shot(cam, "T29_liquid_to_gas");
            yield return new WaitForSeconds(1.0f);

            // Gas -> Solid, ~0.12 s in (pop mid-flight)
            sm.TrySwitch(MatterState.Solid);
            yield return WaitSeconds(0.12f);
            yield return new WaitForEndOfFrame();
            Shot(cam, "T29_gas_to_solid");
        }

        private static IEnumerator WaitSeconds(float s)
        {
            float t = 0f;
            while (t < s) { t += Time.deltaTime; yield return null; }
        }

        private static void Shot(Camera cam, string name)
        {
            var rt = new RenderTexture(1920, 1080, 24, RenderTextureFormat.ARGB32);
            cam.targetTexture = rt;
            cam.Render();
            RenderTexture.active = rt;
            var tex = new Texture2D(1920, 1080, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, 1920, 1080), 0, 0);
            tex.Apply();
            RenderTexture.active = null;
            cam.targetTexture = null;
            System.IO.Directory.CreateDirectory("Screenshots/WingA");
            System.IO.File.WriteAllBytes("Screenshots/WingA/" + name + ".png", tex.EncodeToPNG());
            Object.Destroy(rt); Object.Destroy(tex);
        }
    }
}
