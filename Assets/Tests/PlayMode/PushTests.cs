using System.Collections;
using NUnit.Framework;
using Stateless.Player;
using Stateless.World;
using UnityEngine;
using UnityEngine.TestTools;

namespace Stateless.Tests
{
    /// <summary>C02: push anticipation, hand IK, release (CHARACTER_PLAN 4.1). Runs on the real Wing_A chamber 1 crate.</summary>
    public class PushTests
    {
        private StripStage _st;
        private PushAssist _push;
        private Animator _anim;
        private PushableCrate _crate;
        private Rigidbody _crateRb;

        [UnityTearDown]
        public IEnumerator Restore()
        {
            if (_st != null && _st.Motor != null) _st.Motor.ClearInputOverride();
            yield return SceneIsolation.RestoreEmpty();
        }

        private IEnumerator Setup(float distanceFromFace)
        {
            yield return FrameStrip.Stage(s => _st = s);
            _push = _st.Player.GetComponentInChildren<PushAssist>(true);
            Assert.IsNotNull(_push, "PushAssist missing on the player's solid visual");
            _anim = _push.GetComponent<Animator>();
            _crate = _st.Chamber.GetComponentInChildren<PushableCrate>();
            Assert.IsNotNull(_crate, "no crate in chamber 1");
            _crateRb = _crate.GetComponent<Rigidbody>();
            float faceX = _crate.GetComponentInChildren<Collider>().bounds.max.x;
            _st.Motor.Teleport(new Vector3(faceX + 0.35f + distanceFromFace, 0.1f, _crate.transform.position.z));
            yield return new WaitForSeconds(0.6f);
        }

        [UnityTest]
        public IEnumerator Brace_IsUp_OnFirstFrameCrateMoves()
        {
            yield return Setup(1.5f);
            Vector3 start = _crateRb.position;
            _st.Motor.SetInputOverride(new Vector2(-1f, 0f), false);
            float braceAtMove = -1f;
            float t0 = Time.time;
            while (Time.time - t0 < 4f)
            {
                yield return null;
                if ((_crateRb.position - start).magnitude > 0.01f) { braceAtMove = _push.Brace; break; }
            }
            Assert.GreaterOrEqual(braceAtMove, 0f, "crate never moved");
            Assert.Greater(braceAtMove, 0.9f, "Brace on the first frame the crate moved");
        }

        [UnityTest]
        public IEnumerator Hands_StayOnTargets_WhilePushing()
        {
            yield return Setup(1.5f);
            _st.Motor.SetInputOverride(new Vector2(-1f, 0f), false);
            yield return new WaitForSeconds(1.0f);
            var lh = _anim.GetBoneTransform(HumanBodyBones.LeftHand);
            var rh = _anim.GetBoneTransform(HumanBodyBones.RightHand);
            float maxL = 0f, maxR = 0f, speedSum = 0f; int n = 0;
            float t0 = Time.time;
            float x0 = _crateRb.position.x;
            while (Time.time - t0 < 1.0f)
            {
                yield return new WaitForEndOfFrame();
                Assert.IsTrue(_push.HasTarget, "lost the crate while pushing");
                maxL = Mathf.Max(maxL, Vector3.Distance(lh.position, _push.LeftHandTarget));
                maxR = Mathf.Max(maxR, Vector3.Distance(rh.position, _push.RightHandTarget));
                speedSum += -_crateRb.linearVelocity.x; n++;
                yield return null;
            }
            float steady = (x0 - _crateRb.position.x) / (Time.time - t0);   // displacement speed over the 1 s window
            Debug.Log("[C04] crate steady push speed (displacement) = " + steady.ToString("F3") + " m/s");
            Assert.That(steady, Is.InRange(1.7f, 2.3f), "heavy push: crate speed while pushing");
            Debug.Log("[C02] hand error max L=" + maxL.ToString("F3") + " R=" + maxR.ToString("F3") + "  crate steady speed=" + (speedSum / n).ToString("F3") + " m/s  Effort=" + _push.Effort.ToString("F2") + " Reach=" + _push.Reach.ToString("F2"));
            Assert.Less(maxL, 0.06f, "left hand distance to target");
            Assert.Less(maxR, 0.06f, "right hand distance to target");
        }

        [UnityTest]
        public IEnumerator Brace_Drops_Within150ms_OfRelease()
        {
            yield return Setup(1.5f);
            _st.Motor.SetInputOverride(new Vector2(-1f, 0f), false);
            yield return new WaitForSeconds(1.5f);
            Assert.Greater(_push.Brace, 0.9f);
            _st.Motor.ClearInputOverride();
            float t0 = Time.time;
            yield return new WaitForSeconds(0.15f);
            Assert.Less(_push.Brace, 0.05f, "Brace " + (Time.time - t0).ToString("F3") + " s after release");
        }

        [UnityTest]
        public IEnumerator WalkingPastCrate_NeverRaisesBrace()
        {
            yield return FrameStrip.Stage(s => _st = s);
            _push = _st.Player.GetComponentInChildren<PushAssist>(true);
            _crate = _st.Chamber.GetComponentInChildren<PushableCrate>();
            Bounds b = _crate.GetComponentInChildren<Collider>().bounds;
            // Walk along +Z beside the crate's east face, close enough that the cast sphere sweeps along it.
            _st.Motor.Teleport(new Vector3(b.max.x + 0.35f + 0.1f, 0.1f, b.min.z - 2.5f));
            yield return new WaitForSeconds(0.3f);
            _st.Motor.SetInputOverride(new Vector2(0f, 1f), false);
            float max = 0f;
            float t0 = Time.time;
            while (Time.time - t0 < 2.2f) { yield return null; max = Mathf.Max(max, _push.Brace); }
            Debug.Log("[C02] walk-past max Brace=" + max.ToString("F3") + " player z=" + _st.Player.transform.position.z);
            Assert.Less(max, 0.1f);
        }

        [UnityTest, Explicit("Diagnostic")]
        public IEnumerator Diag_PushTrace()
        {
            yield return Setup(1.5f);
            _st.Motor.SetInputOverride(new Vector2(-1f, 0f), false);
            var sb = new System.Text.StringBuilder("[C04trace] ");
            float t0 = Time.time;
            while (Time.time - t0 < 2.2f)
            {
                yield return new WaitForFixedUpdate();
                sb.AppendFormat("{0:F2}:p{1:F2}/c{2:F2}/{3}  ", Time.time - t0, -_st.Motor.Velocity.x, -_crateRb.linearVelocity.x, _st.Motor.IsPushing ? "P" : "-");
            }
            Debug.Log(sb.ToString());
        }

        /// <summary>Foot skating: while a foot is low (planted), its world speed along the push axis should be small.</summary>
        [UnityTest, Explicit("Diagnostic")]
        public IEnumerator Diag_FootSkate_And_CrateSpeed() { yield return FootSkate(false); }

        [UnityTest, Explicit("Diagnostic")]
        public IEnumerator Diag_FootSkate_FreeRunBaseline() { yield return FootSkate(true); }

        private IEnumerator FootSkate(bool free)
        {
            yield return Setup(1.5f);
            if (free) { _st.Motor.Teleport(new Vector3(5.35f, 0.1f, -1.2f)); yield return new WaitForSeconds(0.5f); }
            _st.Motor.SetInputOverride(new Vector2(-1f, 0f), false);
            var lf = _anim.GetBoneTransform(HumanBodyBones.LeftFoot);
            var rf = _anim.GetBoneTransform(HumanBodyBones.RightFoot);
            var sbs = new System.Text.StringBuilder("[C02skate] by time: ");
            var ly = new System.Collections.Generic.List<float>(); var lvx = new System.Collections.Generic.List<float>();
            var ry = new System.Collections.Generic.List<float>(); var rvx = new System.Collections.Generic.List<float>();
            Vector3 pl = lf.position, pr = rf.position;
            float t0 = Time.time, nextLog = 0.5f;
            while (Time.time - t0 < 2.0f)
            {
                yield return new WaitForEndOfFrame();
                float dt = Time.deltaTime;
                float t = Time.time - t0;
                if (t > 1.1f && t < 1.75f)
                {
                    ly.Add(lf.position.y); lvx.Add((lf.position - pl).x / dt);
                    ry.Add(rf.position.y); rvx.Add((rf.position - pr).x / dt);
                }
                pl = lf.position; pr = rf.position;
                if (t > nextLog) { sbs.AppendFormat("t={0:F1}:crate {1:F2} animSpeed {2:F2} loco {3:F2} effort {4:F2} playerVx {5:F2}; ", t, -_crateRb.linearVelocity.x, _anim.GetFloat("Speed"), _anim.GetFloat("LocoRate"), _push.Effort, -_st.Motor.Velocity.x); nextLog += 0.5f; }
                yield return null;
            }
            System.Func<System.Collections.Generic.List<float>, System.Collections.Generic.List<float>, string> rep = (ys, vs) =>
            {
                float mn = float.MaxValue, mx = float.MinValue; foreach (var y in ys) { mn = Mathf.Min(mn, y); mx = Mathf.Max(mx, y); }
                float sum = 0; int n = 0;
                for (int i = 0; i < ys.Count; i++) if (ys[i] < mn + 0.04f) { sum += Mathf.Abs(vs[i]); n++; }
                var low = new System.Collections.Generic.List<float>();
                for (int i = 0; i < ys.Count; i++) if (ys[i] < mn + 0.04f) low.Add(Mathf.Abs(vs[i]));
                low.Sort();
                float med = low.Count > 0 ? low[low.Count / 2] : -1f;
                return "median|vx|=" + med.ToString("F2") + " minY=" + mn.ToString("F2") + " maxY=" + mx.ToString("F2") + " plantedMean|vx|=" + (n > 0 ? sum / n : -1f).ToString("F2") + " n=" + n + "/" + ys.Count;
            };
            sbs.Append("| L " + rep(ly, lvx) + " | R " + rep(ry, rvx));
            var ser = new System.Text.StringBuilder("[C12series] y:vx ");
            for (int i = 0; i < ly.Count; i += 2) ser.AppendFormat("{0:F2}:{1:F1} ", ly[i], lvx[i]);
            Debug.Log(ser.ToString());
            Debug.Log((free ? "FREE " : "PUSH ") + sbs.ToString());
        }

        /// <summary>Diagnostic for tuning handRotOffsetL/R: logs finger direction and palm normal of both hands while pushing.</summary>
        [UnityTest, Explicit("Diagnostic")]
        public IEnumerator Diag_PalmOrientation()
        {
            yield return Setup(1.5f);
            _st.Motor.SetInputOverride(new Vector2(-1f, 0f), false);
            yield return new WaitForSeconds(1.5f);
            yield return new WaitForEndOfFrame();
            Vector3 n = _push.FaceNormal;
            var sb = new System.Text.StringBuilder("[C02diag] n=" + n + " crateSpeed=" + _push.CrateSpeedAlongAxis.ToString("F2") + "\n");
            foreach (bool left in new[] { true, false })
            {
                var hand = _anim.GetBoneTransform(left ? HumanBodyBones.LeftHand : HumanBodyBones.RightHand);
                var sh = _anim.GetBoneTransform(left ? HumanBodyBones.LeftUpperArm : HumanBodyBones.RightUpperArm);
                var el = _anim.GetBoneTransform(left ? HumanBodyBones.LeftLowerArm : HumanBodyBones.RightLowerArm);
                Vector3 tgt = left ? _push.LeftHandTarget : _push.RightHandTarget;
                float arm = Vector3.Distance(sh.position, el.position) + Vector3.Distance(el.position, hand.position);
                sb.AppendFormat("{0}: handPos={1} target={2} err={3:F3} shoulder={4} shoulder->target={5:F3} armLen={6:F3}\n", left ? "L" : "R",
                    hand.position, tgt, Vector3.Distance(hand.position, tgt), sh.position, Vector3.Distance(sh.position, tgt), arm);
                sb.AppendFormat("   axes: x.n={0:F2} y.n={1:F2} z.n={2:F2} | x.up={3:F2} y.up={4:F2} z.up={5:F2} | x.right={6:F2} y.right={7:F2} z.right={8:F2}\n",
                    Vector3.Dot(hand.right, n), Vector3.Dot(hand.up, n), Vector3.Dot(hand.forward, n),
                    Vector3.Dot(hand.right, Vector3.up), Vector3.Dot(hand.up, Vector3.up), Vector3.Dot(hand.forward, Vector3.up),
                    Vector3.Dot(hand.right, _push.FaceRight), Vector3.Dot(hand.up, _push.FaceRight), Vector3.Dot(hand.forward, _push.FaceRight));
            }
            sb.AppendFormat("player={0} crateFaceX={1} gap={2:F3} Brace={3:F2} Effort={4:F2} Reach={5:F2}\n", _st.Player.transform.position, _crate.GetComponentInChildren<Collider>().bounds.max.x, _push.Gap, _push.Brace, _push.Effort, _push.Reach);
            foreach (bool left in new[] { true, false })
            {
                var hand = _anim.GetBoneTransform(left ? HumanBodyBones.LeftHand : HumanBodyBones.RightHand);
                sb.Append(left ? "L children:" : "R children:");
                foreach (Transform c in hand) sb.Append(" " + c.name + " local=" + hand.InverseTransformPoint(c.position).normalized.ToString("F2"));
                sb.Append(" | thumbs/fingers bones present: " + (_anim.GetBoneTransform(left ? HumanBodyBones.LeftThumbProximal : HumanBodyBones.RightThumbProximal) != null));
                sb.AppendLine();
            }
            Debug.Log(sb.ToString());
        }
    }
}
