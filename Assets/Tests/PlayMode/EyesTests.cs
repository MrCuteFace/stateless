using System.Collections;
using NUnit.Framework;
using Stateless.FX;
using Stateless.Player;
using UnityEngine;
using UnityEngine.TestTools;

namespace Stateless.Tests
{
    /// <summary>C16: the one PlayerEyes object (CHARACTER_PLAN 2.3, 5.5, 5.6). Strips: explicit Strip_C16_* tests in CharacterStripTests.</summary>
    public class EyesTests
    {
        private TestRoom _room;
        private PlayerEyes _eyes;
        private PlayerMorph _morph;

        [TearDown]
        public void TearDown()
        {
            Time.captureDeltaTime = 0f;
            if (_room != null) _room.Destroy();
            _room = null;
        }

        private IEnumerator Setup(float size = 30f)
        {
            _room = TestRooms.CreateWithPrefabPlayer(size);
            _eyes = _room.Player.GetComponentInChildren<PlayerEyes>(true);
            _morph = _room.Player.GetComponent<PlayerMorph>();
            Assert.IsNotNull(_eyes, "PlayerEyes missing from the Player prefab");
            yield return new WaitForSeconds(0.5f);
        }

        private int ActiveEyeQuads()
        {
            int n = 0;
            foreach (var r in _room.Player.GetComponentsInChildren<MeshRenderer>(false))
                if (r.enabled && r.sharedMaterial != null && r.sharedMaterial.shader != null && r.sharedMaterial.shader.name == "Stateless/PlayerEyes") n++;
            return n;
        }

        [UnityTest]
        public IEnumerator Eyes_Hierarchy_Material_And_NoEyesTexture()
        {
            yield return Setup();
            var t = _eyes.transform;
            Assert.AreEqual(_room.Player.transform, t.parent, "Eyes must be a direct child of the Player root");
            Assert.AreEqual("Eyes", t.name);
            Assert.IsNull(t.GetComponentInParent<LiquidVisual>(), "Eyes under a Visual_* root");
            foreach (var n in new[] { "Visual_Solid", "Visual_Liquid", "Visual_Gas" })
                Assert.IsFalse(t.IsChildOf(_room.Player.transform.Find(n)), "Eyes under " + n);
            Assert.IsNotNull(t.Find("EyeL")); Assert.IsNotNull(t.Find("EyeR"));
            foreach (var r in new[] { _eyes.EyeLRenderer, _eyes.EyeRRenderer })
            {
                Assert.AreEqual("Stateless/PlayerEyes", r.sharedMaterial.shader.name);
                Assert.AreEqual("M_PlayerEyes", r.sharedMaterial.name);
                Assert.GreaterOrEqual(r.sortingOrder, 2, "eyes must draw over the gas core (sortingOrder 1)");
                Assert.AreEqual(UnityEngine.Rendering.ShadowCastingMode.Off, r.shadowCastingMode);
                Assert.IsNull(r.GetComponent<Collider>());
            }
            // no baked eyes: the robot uses texture_0_noeyes
            var robot = _room.Player.transform.Find("Visual_Solid");
            var tex = robot.GetComponentInChildren<Renderer>(true).sharedMaterial.GetTexture("_BaseMap");
            Assert.AreEqual("texture_0_noeyes", tex.name);
        }

        [UnityTest]
        public IEnumerator Eyes_Enabled_InAllThreeStates()
        {
            yield return Setup();
            foreach (var s in new[] { MatterState.Solid, MatterState.Liquid, MatterState.Gas, MatterState.Solid })
            {
                _room.StateMachine.TrySwitch(s);
                yield return new WaitForSeconds(0.6f);
                Assert.AreEqual(s, _room.StateMachine.CurrentState);
                Assert.AreEqual(2, ActiveEyeQuads(), s + ": both eye quads must be enabled");
                Assert.Greater(_eyes.CurrentGlow, 0.9f, s + " glow");
                Assert.AreEqual(s == MatterState.Solid ? 1f : 1.25f, _eyes.CurrentSize, 0.01f, s + " size");
                Assert.AreEqual(1f, Vector3.Dot(_eyes.CurrentWeights, MorphTracks.UnitOf(s)), 0.01f, s + " anchor weights");
            }
        }

        [UnityTest]
        public IEnumerator Eyes_NeverVanish_NeverTeleport_InAllSixMorphs()
        {
            yield return Setup();
            Time.captureDeltaTime = 1f / 60f;
            var pairs = new[]
            {
                (MatterState.Solid, MatterState.Liquid), (MatterState.Liquid, MatterState.Gas), (MatterState.Gas, MatterState.Solid),
                (MatterState.Solid, MatterState.Gas), (MatterState.Gas, MatterState.Liquid), (MatterState.Liquid, MatterState.Solid),
            };
            foreach (var (a, b) in pairs)
            {
                _room.StateMachine.TrySwitch(a);
                for (int i = 0; i < 40; i++) yield return null;
                Assert.IsFalse(_morph.IsMorphing);
                int blinksBefore = _eyes.BlinkCount;
                _room.StateMachine.TrySwitch(b);
                Vector3 prev = _eyes.Centre;
                float worst = 0f, minOpen = 9f, minGlow = 9f;
                for (int i = 0; i < 24; i++)
                {
                    yield return null;
                    Assert.AreEqual(2, ActiveEyeQuads(), a + "->" + b + " frame " + i + ": eye quads");
                    worst = Mathf.Max(worst, Vector3.Distance(prev, _eyes.Centre));
                    prev = _eyes.Centre;
                    minOpen = Mathf.Min(minOpen, _eyes.CurrentOpen); minGlow = Mathf.Min(minGlow, _eyes.CurrentGlow);
                    Assert.AreEqual(Mathf.Min(_eyes.EyeLRenderer.transform.position.y, _eyes.EyeRRenderer.transform.position.y) > -5f, true);
                    Assert.Less(Vector3.Distance(_eyes.EyeLRenderer.transform.position, _eyes.EyeRRenderer.transform.position), 0.4f, "pair spread apart (doubled eyes)");
                }
                Debug.Log($"[C16] {a}->{b}: worst eye-centre step {worst:F3} m, min open {minOpen:F2}, min glow {minGlow:F2}");
                Assert.Less(worst, 0.5f, a + "->" + b + " eye centre jumped");
                Assert.Greater(minGlow, 0.9f, a + "->" + b + " eyes dimmed");
                Assert.Greater(minOpen, 0.04f, a + "->" + b + " eyes vanished");
                Assert.AreEqual(blinksBefore, _eyes.BlinkCount, "a blink started during the morph");
            }
        }

        [UnityTest]
        public IEnumerator Eyes_TrackWins_OverBlinkAndExpressions_DuringMorph()
        {
            yield return Setup();
            _room.StateMachine.TrySwitch(MatterState.Liquid);
            yield return null;
            int n = _eyes.BlinkCount;
            _eyes.Express(EyeExpression.Blink);
            _eyes.Express(EyeExpression.Squint);
            yield return null; yield return null;
            Assert.AreEqual(n, _eyes.BlinkCount, "blink accepted during a morph");
            Assert.AreEqual(_eyes.Pose.open, _eyes.CurrentOpen, 0.1f, "track open must win (not the 0.5 squint, not a blink)");
        }

        [UnityTest]
        public IEnumerator Eyes_Blink_WithinSixSeconds_OfIdle()
        {
            yield return Setup();
            int start = _eyes.BlinkCount;
            float end = Time.time + 6f;
            while (Time.time < end && _eyes.BlinkCount == start) yield return null;
            Assert.Greater(_eyes.BlinkCount, start, "no blink within 6 s of idle");
        }

        [UnityTest]
        public IEnumerator Eyes_Blink_ClosesAndReopens()
        {
            yield return Setup();
            Time.captureDeltaTime = 1f / 60f;
            _eyes.Express(EyeExpression.Blink);
            float min = 9f;
            for (int i = 0; i < 20; i++) { yield return null; min = Mathf.Min(min, _eyes.CurrentOpen); }
            Assert.LessOrEqual(min, 0.1f, "the blink must close to ~0.05");
            Assert.AreEqual(1f, _eyes.CurrentOpen, 0.02f, "the blink must reopen");
        }

        [UnityTest]
        public IEnumerator Eyes_Refuse_Squints()
        {
            yield return Setup();
            Time.captureDeltaTime = 1f / 60f;
            var fld = typeof(PlayerStateMachine).GetField("SwitchRefused", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            ((System.Action<MatterState>)fld.GetValue(_room.StateMachine))?.Invoke(MatterState.Gas);
            float min = 9f;
            for (int i = 0; i < 20; i++) { yield return null; min = Mathf.Min(min, _eyes.CurrentOpen); }
            Assert.Less(min, 0.6f, "refuse = squint 0.5");
            Assert.AreEqual(1f, _eyes.CurrentOpen, 0.02f);
        }

        [UnityTest]
        public IEnumerator Eyes_Liquid_MovingNorth_SitOnNorthernHalf()
        {
            yield return Setup(40f);
            var bot = new PlayerBot(_room.Player);
            yield return bot.Switch(MatterState.Liquid);
            yield return new WaitForSeconds(0.5f);
            var motor = _room.Motor;
            foreach (var dir in new[] { new Vector2(0f, 1f), new Vector2(0f, -1f) })
            {
                motor.SetInputOverride(dir, false);
                yield return new WaitForSeconds(1.0f);
                Vector3 centre = _room.Player.transform.position;
                float dz = (_eyes.Centre.z - centre.z) * Mathf.Sign(dir.y);
                Debug.Log($"[C16] liquid moving {(dir.y > 0 ? "north" : "south")}: eyes z offset toward travel = {dz:F3}, speed {motor.Velocity.magnitude:F1}");
                Assert.Greater(dz, 0.03f, "eyes must sit on the half of the blob in the direction of travel");
                Assert.Greater(_eyes.LookDirection.z * dir.y, 0.9f, "look direction follows the movement");
                motor.ClearInputOverride();
                yield return new WaitForSeconds(0.6f);
            }
        }
    }
}
