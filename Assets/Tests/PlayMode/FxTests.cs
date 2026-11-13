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

        // ------------------------------------------------------------------ C17: death, reform, ground shadow

        private static int VisibleRenderers(GameObject player)
        {
            int n = 0;
            foreach (var r in player.GetComponentsInChildren<Renderer>(false))
            {
                if (r is ParticleSystemRenderer) continue;   // bursts belong to the FX, not the body
                if (r.enabled && r.gameObject.activeInHierarchy) n++;
            }
            return n;
        }

        [UnityTest]
        public IEnumerator Death_NoPlayerRendererVisibleAfter300ms_AllForms()
        {
            _room = TestRooms.CreateWithPrefabPlayer(30f);
            var respawn = _room.Player.GetComponent<PlayerRespawn>();
            yield return new WaitForSeconds(0.5f);
            foreach (var s in new[] { MatterState.Solid, MatterState.Liquid, MatterState.Gas })
            {
                if (_room.StateMachine.CurrentState != s)
                {
                    _room.StateMachine.TrySwitch(s);
                    yield return new WaitForSeconds(0.5f);
                }
                Assert.Greater(VisibleRenderers(_room.Player), 0, s + ": nothing visible before the kill");
                respawn.Kill("test");
                yield return new WaitForSeconds(0.3f);
                Assert.AreEqual(0, VisibleRenderers(_room.Player), s + ": a player renderer is still visible 0.3 s after Kill");
                yield return new WaitForSeconds(1.0f);   // respawn (0.8 s) + Reform (0.35 s)
                Assert.IsFalse(respawn.IsDying);
            }
        }

        [UnityTest]
        public IEnumerator Reform_EyesGlowAbove05_AtLeast100msBeforeDissolveReachesZero()
        {
            _room = TestRooms.CreateWithPrefabPlayer(30f);
            var respawn = _room.Player.GetComponent<PlayerRespawn>();
            var morph = _room.Player.GetComponent<PlayerMorph>();
            var eyes = _room.Player.GetComponentInChildren<PlayerEyes>(true);
            yield return new WaitForSeconds(0.5f);
            bool reforming = false; float t = 0f, tGlow = -1f, tDissolve0 = -1f;
            respawn.Respawned += () => { reforming = true; t = 0f; };
            respawn.Kill("test");
            float guard = 0f;
            while (tDissolve0 < 0f && guard < 3f)
            {
                yield return null;
                guard += Time.deltaTime;
                if (!reforming) continue;
                t += Time.deltaTime;
                if (tGlow < 0f && eyes.CurrentGlow > 0.5f) tGlow = t;
                if (morph.Current == MorphId.Reform && morph.AppliedFrame.robot.dissolve <= 0.001f) tDissolve0 = t;
                else if (morph.Current == MorphId.None && t > 0.1f) tDissolve0 = t;   // track finished: dissolve is 0 at rest
            }
            Assert.GreaterOrEqual(tGlow, 0f, "eye glow never exceeded 0.5 during Reform");
            Assert.GreaterOrEqual(tDissolve0, 0f, "robot dissolve never reached 0");
            Assert.GreaterOrEqual(tDissolve0 - tGlow, 0.1f, "glow above 0.5 only " + (tDissolve0 - tGlow) + " s before the dissolve reached 0");
        }

        [UnityTest]
        public IEnumerator ResetReformPlaysAtSpawn_WithoutDeathDelay()
        {
            _room = TestRooms.CreateWithPrefabPlayer(30f);
            var respawn = _room.Player.GetComponent<PlayerRespawn>();
            var morph = _room.Player.GetComponent<PlayerMorph>();
            yield return new WaitForSeconds(0.5f);
            int died = 0, respawned = 0;
            respawn.Died += _ => died++; respawn.Respawned += () => respawned++;
            respawn.NotifyReset();   // what ChamberManager.ResetCurrentChamber does after RespawnPlayer
            yield return null;
            Assert.AreEqual(0, died); Assert.AreEqual(1, respawned);
            Assert.AreEqual(MorphId.Reform, morph.Current);
            Assert.IsFalse(respawn.IsDying);
            yield return new WaitForSeconds(0.45f);
            Assert.AreEqual(MorphId.None, morph.Current);
            Assert.AreEqual(1f, morph.AppliedFrame.robot.presence, 1e-3f);
        }

        private static PlayerGroundShadow ShadowOf(GameObject player) { return player.GetComponentInChildren<PlayerGroundShadow>(true); }

        [UnityTest]
        public IEnumerator GroundShadow_UnderPlayer_AllStates_AndFollowsGasDown()
        {
            _room = TestRooms.CreateWithPrefabPlayer(30f);
            var shadow = ShadowOf(_room.Player);
            Assert.IsNotNull(shadow, "FX/Shadow (PlayerGroundShadow) missing from the Player prefab");
            Assert.AreEqual("Shadow", shadow.transform.name); Assert.AreEqual("FX", shadow.transform.parent.name);
            yield return new WaitForSeconds(0.6f);

            Vector3 q = shadow.Position, pp = _room.Player.transform.position;
            Assert.AreEqual(pp.x, q.x, 0.02f, "Solid x"); Assert.AreEqual(pp.z, q.z, 0.02f, "Solid z");
            Assert.AreEqual(0.02f, q.y, 0.005f, "Solid y (0.02 m above the floor top at y = 0)");
            Assert.AreEqual(0.9f, shadow.Diameter, 0.03f, "Solid diameter");
            Assert.AreEqual(0.45f, shadow.Alpha, 0.03f, "Solid alpha");
            Assert.AreEqual(0.9f, shadow.transform.localScale.x, 0.03f);
            Assert.IsTrue(shadow.GetComponent<MeshRenderer>().enabled);

            _room.StateMachine.TrySwitch(MatterState.Liquid);
            yield return new WaitForSeconds(0.6f);
            Assert.AreEqual(1.3f, shadow.Diameter, 0.03f, "Liquid diameter");
            Assert.AreEqual(0.45f, shadow.Alpha, 0.03f, "Liquid alpha");
            Assert.AreEqual(0.02f, shadow.Position.y, 0.005f, "Liquid y");

            _room.StateMachine.TrySwitch(MatterState.Gas);
            yield return new WaitForSeconds(0.6f);
            Assert.AreEqual(1.0f, shadow.Diameter, 0.03f, "Gas diameter");

            // Gas at 2.8 m: the shadow stays on the floor, faded by (1 - h / 4); then it follows the sinking cloud back down.
            _room.Motor.Teleport(new Vector3(0f, 2.8f, 0f));
            yield return null; yield return null;
            float h = _room.Player.transform.position.y;
            Assert.AreEqual(0.02f, shadow.Position.y, 0.005f, "Gas shadow y");
            Assert.AreEqual(_room.Player.transform.position.x, shadow.Position.x, 0.02f);
            Assert.AreEqual(0.45f * (1f - h / 4f), shadow.Alpha, 0.03f, "Gas alpha at height " + h);
            Assert.Less(shadow.Alpha, 0.2f);
            float a0 = shadow.Alpha;
            yield return new WaitForSeconds(1.5f);   // Gas sinks without input
            Assert.Greater(shadow.Alpha, a0 + 0.05f, "shadow did not darken as the Gas came down");
            Assert.AreEqual(_room.Player.transform.position.x, shadow.Position.x, 0.02f);
        }

        [UnityTest]
        public IEnumerator GroundShadow_SitsOnPuzzleObjects()
        {
            _room = TestRooms.CreateWithPrefabPlayer(30f);
            var shadow = ShadowOf(_room.Player);
            var plate = GameObject.CreatePrimitive(PrimitiveType.Cube);
            plate.transform.SetParent(_room.Root.transform, false);
            plate.transform.position = new Vector3(4f, 0.25f, 0f); plate.transform.localScale = new Vector3(3f, 0.5f, 3f);
            plate.layer = 8;   // Puzzle
            _room.Motor.Teleport(new Vector3(4f, 0.6f, 0f));
            yield return new WaitForSeconds(0.6f);
            Assert.AreEqual(0.52f, shadow.Position.y, 0.01f, "shadow should lie 0.02 m above the Puzzle surface (top y = 0.5)");
            Assert.AreEqual(0.45f, shadow.Alpha, 0.03f);
        }

        [UnityTest]
        public IEnumerator GroundShadow_SitsOnThePressurePlatePad()
        {
            _room = TestRooms.CreateWithPrefabPlayer(30f);
            var shadow = ShadowOf(_room.Player);
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Puzzle/PressurePlate.prefab");
            var plate = Object.Instantiate(prefab, new Vector3(6f, 0f, 0f), Quaternion.identity, _room.Root.transform);
            var surf = plate.GetComponentInChildren<ShadowSurface>(true);
            Assert.IsNotNull(surf, "ShadowSurface missing on the plate pad");
            float padTop = surf.GetComponent<Collider>().bounds.max.y;
            Assert.Greater(padTop, 0.1f);
            _room.Motor.Teleport(new Vector3(6f, padTop + 0.05f, 0f));
            yield return new WaitForSeconds(0.5f);
            // The pad sinks 0.09 m under the player (its ShadowSurface sinks with it): top 0.09 pressed, 0.18 at rest; the shadow is 0.02 above whichever.
            Assert.AreEqual(padTop - 0.09f + 0.02f, shadow.Position.y, 0.035f, "shadow must lie on the (pressed) pad top, not under it. Rest top " + padTop);
        }

        [UnityTest]
        public IEnumerator PlayerWithoutPlayerMorph_KeepsTheOldPopAndVisualToggling()
        {
            _room = TestRooms.CreateWithPrefabPlayer(30f);
            yield return new WaitForSeconds(0.4f);
            var morph = _room.Player.GetComponent<PlayerMorph>();
            Object.Destroy(morph);
            yield return null;
            _room.StateMachine.ExternalVisualControl = false;
            var fx = _room.Player.GetComponent<StateTransitionFx>();
            typeof(StateTransitionFx).GetField("_morph", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).SetValue(fx, null);
            var sol = _room.Player.transform.Find("Visual_Solid").gameObject; var liq = _room.Player.transform.Find("Visual_Liquid").gameObject;
            _room.StateMachine.TrySwitch(MatterState.Liquid);
            yield return null;
            Assert.IsFalse(sol.activeSelf); Assert.IsTrue(liq.activeSelf);
            var respawn = _room.Player.GetComponent<PlayerRespawn>();
            respawn.Kill("test");
            yield return null;
            Assert.IsFalse(liq.activeSelf, "legacy death path should hide the visuals when there is no PlayerMorph");
            yield return new WaitForSeconds(1.0f);
            Assert.IsTrue(_room.Player.transform.Find("Visual_" + _room.StateMachine.CurrentState).gameObject.activeSelf);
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
