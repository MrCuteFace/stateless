using System.Collections;
using NUnit.Framework;
using Stateless.Player;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;
using UnityEngine.TestTools;

namespace Stateless.Tests
{
    /// <summary>C12: morph clips wired into the Animator, fidget / refuse states, and the three pose fixes.</summary>
    public class MorphClipTests
    {
        private TestRoom _room;
        private GameObject _extra;

        [TearDown]
        public void TearDown()
        {
            Time.captureDeltaTime = 0f;
            if (_extra != null) Object.Destroy(_extra);
            if (_room != null) _room.Destroy();
            _room = null;
        }

        private IEnumerator Setup()
        {
            _room = TestRooms.CreateWithPrefabPlayer(40f);
            yield return new WaitForSeconds(0.5f);
        }

        private Animator SolidAnim() { return _room.Player.transform.Find("Visual_Solid").GetComponent<Animator>(); }

        [Test]
        public void Controller_HasClipStates_AndClipsAreHumanAndSized()
        {
            var ctrl = AssetDatabase.LoadAssetAtPath<AnimatorController>("Assets/Animators/PlayerRobot_Wing.controller");
            Assert.IsNotNull(ctrl);
            var names = new System.Collections.Generic.Dictionary<string, AnimatorState>();
            foreach (var s in ctrl.layers[0].stateMachine.states) names[s.state.name] = s.state;
            foreach (var n in new[] { "Morph_Melt", "Morph_Puff", "Morph_Rise", "Morph_Condense", "Idle_Fidget", "Refuse" })
            {
                Assert.IsTrue(names.ContainsKey(n), "state " + n + " missing");
                var clip = names[n].motion as AnimationClip;
                Assert.IsNotNull(clip, n + " has no clip");
                Assert.IsTrue(clip.isHumanMotion, n + " is not Humanoid");
            }
            Assert.AreEqual(0.3f, ((AnimationClip)names["Morph_Melt"].motion).length, 0.02f, "morph clips are 10 frames at 30 fps");
            Assert.AreEqual(0.3f, ((AnimationClip)names["Morph_Condense"].motion).length, 0.02f);
            var carry = ctrl.layers[2].stateMachine.states[0].state.motion as AnimationClip;
            Assert.IsNotNull(carry);
            Assert.AreEqual("Carry_Hold", carry.name, "Carry layer uses Carry_Hold");
        }

        // Watches the Solid animator for `seconds`: longest run of frames in an out-clip state (Melt/Puff) while gameplay is Solid,
        // and the first time it is current in Locomotion or Fall ("Name@seconds").
        private IEnumerator Watch(float seconds, string want, System.Action<int, string> done)
        {
            var anim = SolidAnim();
            int run = 0, max = 0;
            string first = null;
            bool seenRise = false;
            float t0 = Time.time;
            while (Time.time - t0 < seconds)
            {
                yield return null;
                if (_room.StateMachine.CurrentState == MatterState.Solid && anim.gameObject.activeInHierarchy)
                {
                    var si = anim.GetCurrentAnimatorStateInfo(0);
                    bool outClip = (si.IsName("Morph_Melt") || si.IsName("Morph_Puff")) && !anim.IsInTransition(0);
                    run = outClip ? run + 1 : 0;
                    max = Mathf.Max(max, run);
                    if (si.IsName("Morph_Rise") || si.IsName("Morph_Condense")) seenRise = true;
                    // Locomotion only counts after the morph clip state has been left again (a re-activated Animator starts in Locomotion).
                    if (first == null && want == "Locomotion" && seenRise && si.IsName("Locomotion")) first = "Locomotion@" + (Time.time - t0).ToString("F2");
                    if (first == null && want == "Fall" && si.IsName("Fall")) first = "Fall@" + (Time.time - t0).ToString("F2");
                }
            }
            done(max, first);
        }

        private static float At(string s) { return float.Parse(s.Substring(s.IndexOf('@') + 1)); }

        [UnityTest]
        public IEnumerator LiquidToSolid_ReturnsToLocomotion_Within045s()
        {
            yield return Setup();
            _room.StateMachine.ForceSwitch(MatterState.Liquid);
            yield return new WaitForSeconds(0.6f);
            _room.StateMachine.TrySwitch(MatterState.Solid);
            string first = null; int maxOut = -1;
            yield return Watch(0.8f, "Locomotion", (m, f) => { maxOut = m; first = f; });
            Debug.Log("[C12] L->S first state: " + first + " maxOutClipFrames=" + maxOut);
            Assert.IsNotNull(first, "never reached Locomotion/Fall");
            Assert.IsTrue(first.StartsWith("Locomotion"), first);
            Assert.LessOrEqual(At(first), 0.45f, "Locomotion reached late: " + first);
            Assert.LessOrEqual(maxOut, 1, "an out-clip state stayed active for more than one frame while Solid");
        }

        [UnityTest]
        public IEnumerator GasToSolid_MidAir_ReachesFall_Within045s()
        {
            yield return Setup();
            _room.StateMachine.ForceSwitch(MatterState.Gas);
            _room.Motor.Teleport(new Vector3(0f, 6f, 0f));
            yield return new WaitForSeconds(0.5f);
            _room.StateMachine.TrySwitch(MatterState.Solid);
            string first = null; int maxOut = -1;
            yield return Watch(0.6f, "Fall", (m, f) => { maxOut = m; first = f; });
            Debug.Log("[C12] G->S mid-air first state: " + first + " maxOutClipFrames=" + maxOut);
            Assert.IsNotNull(first, "never reached Locomotion/Fall");
            Assert.IsTrue(first.StartsWith("Fall"), "expected Fall, got " + first);
            Assert.LessOrEqual(At(first), 0.45f, "Fall reached late: " + first);
            Assert.LessOrEqual(maxOut, 1);
        }

        [UnityTest]
        public IEnumerator SolidToLiquidAndGas_OutClipNeverLingersInSolid()
        {
            yield return Setup();
            int maxOut = 0;
            foreach (var target in new[] { MatterState.Liquid, MatterState.Gas })
            {
                _room.StateMachine.ForceSwitch(target);
                yield return new WaitForSeconds(0.1f);
                _room.StateMachine.ForceSwitch(MatterState.Solid);   // quick return while the Melt/Puff clip may still be running
                int m = 0;
                yield return Watch(0.7f, "Locomotion", (x, f) => m = x);
                maxOut = Mathf.Max(maxOut, m);
                yield return new WaitForSeconds(0.3f);
            }
            Assert.LessOrEqual(maxOut, 1, "Melt/Puff state active for more than one frame while Solid");
        }

        [UnityTest]
        public IEnumerator Refuse_PlaysOnSwitchRefused_AndReturns()
        {
            yield return Setup();
            var anim = SolidAnim();
            var fld = typeof(PlayerStateMachine).GetField("SwitchRefused", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            ((System.Action<MatterState>)fld.GetValue(_room.StateMachine))?.Invoke(MatterState.Gas);
            yield return null;
            yield return null;
            Assert.IsTrue(anim.GetCurrentAnimatorStateInfo(0).IsName("Refuse") || (anim.IsInTransition(0) && anim.GetNextAnimatorStateInfo(0).IsName("Refuse")), "Refuse not entered");
            yield return new WaitForSeconds(0.6f);
            Assert.IsTrue(anim.GetCurrentAnimatorStateInfo(0).IsName("Locomotion"), "did not return to Locomotion");
        }

        [UnityTest]
        public IEnumerator IdleFidget_StartsAfterAboutFourSeconds_AndReturns()
        {
            yield return Setup();
            _room.Motor.Teleport(new Vector3(0f, 0.1f, 0f));
            var anim = SolidAnim();
            float t0 = Time.time, started = -1f;
            while (Time.time - t0 < 8f && started < 0f)
            {
                yield return null;
                if (anim.GetCurrentAnimatorStateInfo(0).IsName("Idle_Fidget") || (anim.IsInTransition(0) && anim.GetNextAnimatorStateInfo(0).IsName("Idle_Fidget"))) started = Time.time - t0;
            }
            Debug.Log("[C12] idle fidget started at " + started.ToString("F2") + " s");
            Assert.Greater(started, 3.0f, "fidget too early");
            Assert.Less(started, 6.5f, "fidget too late");
            yield return new WaitForSeconds(2.6f);
            Assert.IsTrue(anim.GetCurrentAnimatorStateInfo(0).IsName("Locomotion"), "did not return to Locomotion after the fidget");
        }

        [UnityTest]
        public IEnumerator Run_TorsoLeanStaysUnder15Degrees()
        {
            _room = TestRooms.CreateWithPrefabPlayer(80f);
            yield return new WaitForSeconds(0.5f);
            _room.Motor.Teleport(new Vector3(-30f, 0.05f, 0f));
            yield return new WaitForSeconds(0.4f);
            var ctl = SolidAnim().GetComponent<SolidVisualController>();
            _room.Motor.SetInputOverride(new Vector2(1f, 0f), false);
            float max = -99f, speed = 0f;
            float t0 = Time.time;
            while (Time.time - t0 < 3f)
            {
                yield return null;
                if (Time.time - t0 > 1.5f) { max = Mathf.Max(max, ctl.DiagLeanAfter); speed = _room.Motor.Velocity.magnitude; }
            }
            _room.Motor.ClearInputOverride();
            Debug.Log("[C12] run speed " + speed.ToString("F1") + " max torso lean " + max.ToString("F1"));
            Assert.Greater(speed, 7f, "did not reach run speed");
            Assert.Less(max, 15f, "torso lean at speed");
        }

        [UnityTest]
        public IEnumerator Pickup_TorsoPitchStaysUnder45Degrees_AndSquatPeaks()
        {
            yield return Setup();
            _room.Motor.Teleport(new Vector3(0f, 0.1f, 0f));
            yield return new WaitForSeconds(0.8f);
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Puzzle/Fuse.prefab");
            var carry = _room.Player.GetComponent<PlayerCarry>();
            var vis = SolidAnim();
            _extra = Object.Instantiate(prefab, _room.Player.transform.position + vis.transform.forward * 1f + Vector3.up * 0.3f, Quaternion.identity);
            yield return new WaitForSeconds(1f);
            var ctl = vis.GetComponent<SolidVisualController>();
            Assert.IsTrue(carry.TryPickup());
            float maxLean = -99f, maxSquat = 0f, t0 = Time.time;
            while (Time.time - t0 < 1.0f) { yield return null; maxLean = Mathf.Max(maxLean, ctl.DiagLeanAfter); maxSquat = Mathf.Max(maxSquat, ctl.DiagSquat); }
            Debug.Log("[C12] pickup max torso pitch " + maxLean.ToString("F1") + " squat " + maxSquat.ToString("F2"));
            Assert.Greater(maxSquat, 0.95f, "squat never reached the bottom");
            Assert.Less(maxLean, 45f, "torso pitch");
            Assert.AreEqual(0f, ctl.DiagSquat, 0.01f, "squat did not end");
        }
    }
}
