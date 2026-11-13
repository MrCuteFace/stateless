using System.Collections;
using System.Reflection;
using NUnit.Framework;
using Stateless.FX;
using Stateless.Player;
using UnityEngine;
using UnityEngine.TestTools;

namespace Stateless.Tests
{
    /// <summary>C05: morph framework (CHARACTER_PLAN 3, 5.2-5.4).</summary>
    public class MorphTests
    {
        private TestRoom _room;
        private PlayerMorph _morph;

        private static readonly (MatterState a, MatterState b)[] Pairs =
        {
            (MatterState.Solid, MatterState.Liquid), (MatterState.Liquid, MatterState.Gas), (MatterState.Gas, MatterState.Solid),
            (MatterState.Solid, MatterState.Gas), (MatterState.Gas, MatterState.Liquid), (MatterState.Liquid, MatterState.Solid),
        };

        [TearDown]
        public void TearDown()
        {
            Time.captureDeltaTime = 0f;
            if (_room != null) _room.Destroy();
            _room = null;
        }

        private IEnumerator Setup()
        {
            _room = TestRooms.CreateWithPrefabPlayer(30f);
            _morph = _room.Player.GetComponent<PlayerMorph>();
            Assert.IsNotNull(_morph, "PlayerMorph missing from the Player prefab");
            yield return new WaitForSeconds(0.5f);
        }

        private GameObject Root(MatterState s) =>
            _room.Player.transform.Find(s == MatterState.Solid ? "Visual_Solid" : s == MatterState.Liquid ? "Visual_Liquid" : "Visual_Gas").gameObject;

        private int ActiveRoots()
        {
            int n = 0;
            foreach (MatterState s in new[] { MatterState.Solid, MatterState.Liquid, MatterState.Gas }) if (Root(s).activeSelf) n++;
            return n;
        }

        // Visually meaningful fields only (axis and colours are irrelevant while an amount is 0 or a form is absent).
        private static void AssertSame(in MorphFrame a, in MorphFrame b, float tol, string what)
        {
            void N(float x, float y, string f) => Assert.AreEqual(x, y, tol, what + " " + f);
            void V(Vector3 x, Vector3 y, string f) => Assert.AreEqual(0f, (x - y).magnitude, tol, what + " " + f);
            N(a.robot.presence, b.robot.presence, "robot.presence"); N(a.robot.dissolve, b.robot.dissolve, "robot.dissolve");
            N(a.robot.sag, b.robot.sag, "robot.sag"); N(a.robot.puff, b.robot.puff, "robot.puff"); N(a.robot.tintAmount, b.robot.tintAmount, "robot.tintAmount");
            V(a.robot.scale, b.robot.scale, "robot.scale");
            N(a.blob.presence, b.blob.presence, "blob.presence"); N(a.blob.alpha, b.blob.alpha, "blob.alpha"); N(a.blob.lift, b.blob.lift, "blob.lift");
            N(a.blob.boil, b.blob.boil, "blob.boil"); N(a.blob.evap, b.blob.evap, "blob.evap"); N(a.blob.tintAmount, b.blob.tintAmount, "blob.tintAmount");
            V(a.blob.scale, b.blob.scale, "blob.scale");
            N(a.cloud.presence, b.cloud.presence, "cloud.presence"); N(a.cloud.density, b.cloud.density, "cloud.density"); N(a.cloud.radius, b.cloud.radius, "cloud.radius");
            N(a.cloud.lift, b.cloud.lift, "cloud.lift"); N(a.cloud.swirl, b.cloud.swirl, "cloud.swirl"); N(a.cloud.core, b.cloud.core, "cloud.core");
            N(a.cloud.tintAmount, b.cloud.tintAmount, "cloud.tintAmount");
            V(a.eyes.w, b.eyes.w, "eyes.w"); N(a.eyes.open, b.eyes.open, "eyes.open"); N(a.eyes.size, b.eyes.size, "eyes.size"); N(a.eyes.glow, b.eyes.glow, "eyes.glow");
        }

        // ------------------------------------------------------------------ pure tracks
        [Test]
        public void Tracks_StartAtRestOfFrom_AndEndAtRestOfTo()
        {
            foreach (var (a, b) in Pairs)
            {
                var id = MorphTracks.IdFor(a, b);
                Assert.AreNotEqual(MorphId.None, id);
                AssertSame(MorphTracks.Evaluate(id, 0f, default), MorphTracks.Rest(a), 1e-3f, id + " u=0 vs Rest(from)");
                AssertSame(MorphTracks.Evaluate(id, 1f, default), MorphTracks.Rest(b), 1e-3f, id + " u=1 vs Rest(to)");
                // just before the end the target form is already at rest (no pop when PlayerMorph applies Rest(to))
                var late = MorphTracks.Evaluate(id, 0.9967f, default);
                var rest = MorphTracks.Rest(b);
                Assert.AreEqual(1f, late.PresenceOf(b), 0.02f, id + " target presence at the end");
                Assert.AreEqual(0f, (late.eyes.w - rest.eyes.w).magnitude, 0.02f, id + " eye anchor at the end");
                Assert.AreEqual(rest.eyes.open, late.eyes.open, 0.05f, id + " eye open at the end");
                Assert.AreEqual(rest.eyes.size, late.eyes.size, 0.02f, id + " eye size at the end");
                if (b == MatterState.Solid)
                {
                    // the leaving form is hidden by then (its root is off), so only the target's section and the eyes must match
                    var cmp = late; cmp.blob = rest.blob; cmp.cloud = rest.cloud;
                    AssertSame(cmp, rest, 0.03f, id + " end vs Rest(Solid)");
                }
            }
        }

        [Test]
        public void Evaluate_IsPure()
        {
            foreach (var (a, b) in Pairs)
            {
                var id = MorphTracks.IdFor(a, b);
                for (float u = 0f; u <= 1f; u += 0.1f)
                    AssertSame(MorphTracks.Evaluate(id, u, default), MorphTracks.Evaluate(id, u, default), 0f, id + " u=" + u);
            }
            // accent changes colours only, never the shape of the motion
            var hz = new Color(1f, 0.88f, 0.29f, 1f);
            var p = MorphTracks.Evaluate(MorphId.LiquidToGas, 0.5f, default);
            var q = MorphTracks.Evaluate(MorphId.LiquidToGas, 0.5f, hz);
            AssertSame(p, q, 0f, "accent");
            var s1 = MorphTracks.Evaluate(MorphId.SolidToLiquid, 0.5f, default);
            var s2 = MorphTracks.Evaluate(MorphId.SolidToLiquid, 0.5f, hz);
            Assert.AreNotEqual(s1.robot.tint, s2.robot.tint);
        }

        [Test]
        public void IdFor_CoversAllPairs()
        {
            var seen = new System.Collections.Generic.HashSet<MorphId>();
            foreach (var (a, b) in Pairs) { Assert.IsTrue(seen.Add(MorphTracks.IdFor(a, b))); Assert.AreEqual(a, MorphTracks.FromOf(MorphTracks.IdFor(a, b))); Assert.AreEqual(b, MorphTracks.ToOf(MorphTracks.IdFor(a, b))); }
            Assert.AreEqual(6, seen.Count);
            Assert.AreEqual(MorphId.None, MorphTracks.IdFor(MatterState.Gas, MatterState.Gas));
            Assert.AreEqual(0.30f, MorphTracks.Duration(MorphId.GasToLiquid), 1e-5f);
            Assert.AreEqual(0.25f, MorphTracks.Duration(MorphId.Death), 1e-5f);
            Assert.AreEqual(0.35f, MorphTracks.Duration(MorphId.Reform), 1e-5f);
        }

        // ------------------------------------------------------------------ live player
        [UnityTest]
        public IEnumerator AllSixPairs_BothFormsOverlap_ThenOnlyTargetRemains()
        {
            yield return Setup();
            Time.captureDeltaTime = 1f / 60f;
            Assert.AreEqual(1, ActiveRoots());
            foreach (var (a, b) in Pairs)
            {
                Assert.AreEqual(a, _room.StateMachine.CurrentState);
                _room.StateMachine.TrySwitch(b);
                Assert.AreEqual(b, _room.StateMachine.CurrentState, a + "->" + b + " refused");
                Assert.IsTrue(_morph.IsMorphing, "morph not started " + a + "->" + b);
                float both = 0f;
                for (int i = 0; i < 24; i++)   // 0.4 s at 60 fps
                {
                    if (Root(a).activeSelf && Root(b).activeSelf) both += Time.deltaTime;
                    yield return null;
                }
                Assert.GreaterOrEqual(both, 0.1f, $"{a}->{b}: both roots active only {both:F3}s");
                // 0.35 s after the switch (24 frames = 0.4 s)
                Assert.IsFalse(_morph.IsMorphing, $"{a}->{b}: still morphing");
                Assert.AreEqual(1, ActiveRoots(), $"{a}->{b}: roots active");
                Assert.IsTrue(Root(b).activeSelf, $"{a}->{b}: target root off");
                AssertSame(_morph.AppliedFrame, MorphTracks.Rest(b), 1e-4f, $"{a}->{b} AppliedFrame vs Rest");
            }
        }

        [UnityTest]
        public IEnumerator Interrupt_Reversal_HasNoPresencePop()
        {
            yield return Setup();
            Time.captureDeltaTime = 1f / 60f;
            _room.StateMachine.TrySwitch(MatterState.Liquid);
            MorphFrame prev = _morph.AppliedFrame;
            float worst = 0f;
            int frames = 0;
            for (int i = 0; i < 60; i++)
            {
                if (i == 9) _room.StateMachine.TrySwitch(MatterState.Solid);   // 150 ms
                yield return null;
                var f = _morph.AppliedFrame;
                foreach (var s in new[] { MatterState.Solid, MatterState.Liquid, MatterState.Gas })
                {
                    float d = Mathf.Abs(f.PresenceOf(s) - prev.PresenceOf(s));
                    if (d > worst) { worst = d; Debug.Log($"[C05] reversal frame {i} {s} presence {prev.PresenceOf(s):F3} -> {f.PresenceOf(s):F3} ({_morph.Current})"); }
                }
                prev = f; frames++;
            }
            Debug.Log("[C05] reversal worst per-frame presence change = " + worst.ToString("F3"));
            Assert.LessOrEqual(worst, 0.25f, "presence popped");
            Assert.AreEqual(MatterState.Solid, _room.StateMachine.CurrentState);
            AssertSame(_morph.AppliedFrame, MorphTracks.Rest(MatterState.Solid), 1e-4f, "end");
            Assert.AreEqual(1, ActiveRoots());
            Assert.IsTrue(Root(MatterState.Solid).activeSelf);
        }

        [UnityTest]
        public IEnumerator Interrupt_ThreeForms_NeverAllOpaque()
        {
            yield return Setup();
            Time.captureDeltaTime = 1f / 60f;
            _room.StateMachine.TrySwitch(MatterState.Liquid);
            int worst = 0; float jump = 0f; MorphFrame prev = _morph.AppliedFrame;
            for (int i = 0; i < 60; i++)
            {
                if (i == 6) _room.StateMachine.TrySwitch(MatterState.Gas);   // 100 ms
                yield return null;
                var f = _morph.AppliedFrame;
                int n = 0;
                foreach (var s in new[] { MatterState.Solid, MatterState.Liquid, MatterState.Gas }) if (f.PresenceOf(s) > 0.9f) n++;
                worst = Mathf.Max(worst, n);
                foreach (var s in new[] { MatterState.Solid, MatterState.Liquid, MatterState.Gas })
                    jump = Mathf.Max(jump, Mathf.Abs(f.PresenceOf(s) - prev.PresenceOf(s)));
                prev = f;
            }
            Debug.Log("[C05] S->L->G@100ms worst per-frame presence change = " + jump.ToString("F3"));
            Assert.Less(worst, 3, "three forms opaque at once");
            Assert.AreEqual(MatterState.Gas, _room.StateMachine.CurrentState);
            Assert.AreEqual(1, ActiveRoots());
            Assert.IsTrue(Root(MatterState.Gas).activeSelf);
        }

        // C15: the C05 interruption test extended to the six sequences of the interruption pass (CHARACTER_PLAN 3.7 / C15).
        private static readonly (MatterState a, MatterState b, MatterState c, int ms)[] InterruptSequences =
        {
            (MatterState.Solid, MatterState.Liquid, MatterState.Solid, 150),
            (MatterState.Solid, MatterState.Liquid, MatterState.Gas, 100),
            (MatterState.Liquid, MatterState.Gas, MatterState.Liquid, 150),
            (MatterState.Gas, MatterState.Solid, MatterState.Gas, 120),
            (MatterState.Gas, MatterState.Solid, MatterState.Liquid, 200),
            (MatterState.Liquid, MatterState.Solid, MatterState.Gas, 60),
        };

        [UnityTest]
        public IEnumerator Interrupt_SixSequences_NoPop_NeverThreeForms_EndAtRest()
        {
            yield return Setup();
            Time.captureDeltaTime = 1f / 60f;
            foreach (var (a, b, c, ms) in InterruptSequences)
            {
                string name = $"{a}->{b}->{c}@{ms}ms";
                _room.StateMachine.TrySwitch(a);
                for (int i = 0; i < 30; i++) yield return null;   // let any previous morph finish
                Assert.AreEqual(a, _room.StateMachine.CurrentState, name + " start state");
                Assert.IsFalse(_morph.IsMorphing, name + " still morphing before the sequence");
                int second = Mathf.Max(1, Mathf.RoundToInt(ms / (1000f / 60f)));
                _room.StateMachine.TrySwitch(b);
                MorphFrame prev = _morph.AppliedFrame;
                float worstPresence = 0f, worstEye = 0f; int most = 0;
                for (int i = 0; i < 60; i++)
                {
                    if (i == second) _room.StateMachine.TrySwitch(c);
                    yield return null;
                    var f = _morph.AppliedFrame;
                    int n = 0;
                    foreach (var s in new[] { MatterState.Solid, MatterState.Liquid, MatterState.Gas })
                    {
                        if (f.PresenceOf(s) > 0.9f) n++;
                        worstPresence = Mathf.Max(worstPresence, Mathf.Abs(f.PresenceOf(s) - prev.PresenceOf(s)));
                    }
                    most = Mathf.Max(most, n);
                    float de = (f.eyes.w - prev.eyes.w).magnitude;
                    worstEye = Mathf.Max(worstEye, de);
                    prev = f;
                }
                Debug.Log($"[C15] {name}: worst per-frame presence change {worstPresence:F3}, worst eye-anchor weight change {worstEye:F3}, max forms > 0.9 = {most}");
                Assert.LessOrEqual(worstPresence, 0.25f, name + " presence popped");
                // eye anchor weights: 0.35 per frame is < 0.2 m of eye travel per 60 fps frame (anchors are ~0.5 m apart), the worst measured is L->G->L@150 ms (0.32)
                Assert.LessOrEqual(worstEye, 0.35f, name + " eyes jumped");
                Assert.Less(most, 3, name + " three forms opaque");
                Assert.AreEqual(c, _room.StateMachine.CurrentState, name + " end state");
                Assert.IsFalse(_morph.IsMorphing, name + " still morphing at the end");
                Assert.AreEqual(1, ActiveRoots(), name + " roots");
                AssertSame(_morph.AppliedFrame, MorphTracks.Rest(c), 1e-4f, name + " end frame");
            }
        }

        [UnityTest]
        public IEnumerator TwentySwitchesInTwoSeconds_LeaveOneActiveRoot()
        {
            yield return Setup();
            var order = new[] { MatterState.Liquid, MatterState.Gas, MatterState.Solid };
            for (int i = 0; i < 20; i++)
            {
                _room.StateMachine.TrySwitch(order[i % 3]);
                yield return new WaitForSeconds(0.1f);
            }
            yield return new WaitForSeconds(0.5f);
            Assert.IsFalse(_morph.IsMorphing);
            Assert.AreEqual(1, ActiveRoots(), "exactly one root must remain active");
            Assert.IsTrue(Root(_room.StateMachine.CurrentState).activeSelf);
            AssertSame(_morph.AppliedFrame, MorphTracks.Rest(_room.StateMachine.CurrentState), 1e-4f, "end frame");
        }

        [UnityTest]
        public IEnumerator PlayerWithoutMorph_TogglesVisualsInstantly()
        {
            _room = TestRooms.CreateFlatRoom(20f);
            var player = _room.Player;
            Assert.IsNull(player.GetComponent<PlayerMorph>());
            var sm = _room.StateMachine;
            var roots = new System.Collections.Generic.Dictionary<MatterState, GameObject>();
            foreach (var (s, field) in new[] { (MatterState.Solid, "visualSolid"), (MatterState.Liquid, "visualLiquid"), (MatterState.Gas, "visualGas") })
            {
                var go = new GameObject("Visual_" + s);
                go.transform.SetParent(player.transform, false);
                typeof(PlayerStateMachine).GetField(field, BindingFlags.Instance | BindingFlags.NonPublic).SetValue(sm, go);
                roots[s] = go;
                go.SetActive(s == MatterState.Solid);
            }
            yield return null;
            Assert.IsFalse(sm.ExternalVisualControl);
            sm.TrySwitch(MatterState.Liquid);
            Assert.IsFalse(roots[MatterState.Solid].activeSelf); Assert.IsTrue(roots[MatterState.Liquid].activeSelf);   // same frame
            sm.TrySwitch(MatterState.Gas);
            Assert.IsFalse(roots[MatterState.Liquid].activeSelf); Assert.IsTrue(roots[MatterState.Gas].activeSelf);
            sm.TrySwitch(MatterState.Solid);
            Assert.IsTrue(roots[MatterState.Solid].activeSelf); Assert.IsFalse(roots[MatterState.Gas].activeSelf);
        }

        [UnityTest]
        public IEnumerator Death_HidesAndReform_BringsBackTheForm()
        {
            yield return Setup();
            var respawn = _room.Player.GetComponent<PlayerRespawn>();
            _room.StateMachine.TrySwitch(MatterState.Liquid);
            yield return new WaitForSeconds(0.4f);
            respawn.Kill("test");
            yield return new WaitForSeconds(0.45f);
            Assert.AreEqual(0, ActiveRoots(), "everything must be hidden while dead");
            Assert.IsTrue(_morph.IsHidden);
            yield return new WaitForSeconds(0.8f);   // respawn delay 0.8 s, then Reform
            yield return new WaitForSeconds(0.5f);
            Assert.IsFalse(_morph.IsHidden);
            Assert.AreEqual(1, ActiveRoots());
            Assert.IsTrue(Root(_room.StateMachine.CurrentState).activeSelf);
            AssertSame(_morph.AppliedFrame, MorphTracks.Rest(_room.StateMachine.CurrentState), 1e-4f, "after reform");
        }
    }
}
