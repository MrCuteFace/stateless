using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using Stateless.Player;
using Stateless.World;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;

namespace Stateless.Tests
{
    public class AnimatorTests
    {
        private const string VisualPath = "Assets/Prefabs/Player/Visual_Solid_Robot.prefab";
        private TestRoom _room;
        private Animator _anim;
        private GameObject _extra;

        [TearDown]
        public void TearDown()
        {
            if (_extra != null) Object.Destroy(_extra);
            if (_room != null) _room.Destroy();
            _room = null;
        }

        private IEnumerator Setup()
        {
            _room = TestRooms.CreateFlatRoom(60f);
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(VisualPath);
            Assert.IsNotNull(prefab, "Visual_Solid_Robot prefab missing");
            var vis = Object.Instantiate(prefab, _room.Player.transform);
            vis.transform.localPosition = Vector3.zero;
            _anim = vis.GetComponent<Animator>();
            yield return new WaitForFixedUpdate();
            yield return null;
        }

        private bool In(string state) { return _anim.GetCurrentAnimatorStateInfo(0).IsName(state); }

        [UnityTest]
        public IEnumerator Animator_States_Follow_Motor()
        {
            yield return Setup();
            _room.Motor.Teleport(new Vector3(-25f, 0.05f, 0f));
            yield return new WaitForSeconds(0.5f);
            Assert.IsTrue(In("Locomotion"));

            _room.Motor.SetInputOverride(new Vector2(1f, 0f), false);
            yield return new WaitForSeconds(2.2f);
            Assert.IsTrue(In("Locomotion"), "moving: not in Locomotion");
            Assert.Greater(_anim.GetFloat("Speed"), 5f);
            _room.Motor.ClearInputOverride();
            yield return new WaitForSeconds(1.0f);
            Assert.Less(_anim.GetFloat("Speed"), 0.5f);

            var seen = new HashSet<string>();
            _room.Motor.QueueJump();
            float end = Time.time + 1.5f;
            while (Time.time < end)
            {
                foreach (var n in new[] { "JumpBegin", "Fall", "Land", "Locomotion" })
                    if (In(n)) seen.Add(n);
                yield return null;
            }
            Assert.IsTrue(seen.Contains("JumpBegin") || seen.Contains("Fall"), "jump never left Locomotion: " + string.Join(",", seen));
            Assert.IsTrue(In("Locomotion"), "did not return to Locomotion; seen " + string.Join(",", seen));
        }

        // ---- Screenshots (evidence for T14). Writes PNGs to Screenshots/WingA. ----
        private static void Shot(Camera cam, string name)
        {
            var rt = new RenderTexture(960, 540, 24);
            cam.targetTexture = rt;
            cam.Render();
            RenderTexture.active = rt;
            var tex = new Texture2D(960, 540, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, 960, 540), 0, 0);
            tex.Apply();
            RenderTexture.active = null;
            cam.targetTexture = null;
            Directory.CreateDirectory("Screenshots/WingA");
            File.WriteAllBytes("Screenshots/WingA/" + name + ".png", tex.EncodeToPNG());
            Object.Destroy(rt); Object.Destroy(tex);
        }

        private Camera SideCam()
        {
            var go = new GameObject("ShotCam"); _extra = go;
            var cam = go.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.05f, 0.06f, 0.09f);
            cam.fieldOfView = 35f;
            var l = new GameObject("L").AddComponent<Light>(); l.type = LightType.Directional; l.transform.SetParent(go.transform);
            l.transform.rotation = Quaternion.Euler(50f, -140f, 0f); l.intensity = 1.5f;
            return cam;
        }

        private void Follow(Camera cam, Vector3 offset)
        {
            var p = _room.Player.transform.position;
            cam.transform.position = p + offset;
            cam.transform.LookAt(p + Vector3.up * 0.9f);
        }

        [UnityTest]
        public IEnumerator Capture_T14_Screenshots()
        {
            yield return Setup();
            var cam = SideCam();
            _room.Motor.Teleport(new Vector3(-25f, 0.05f, 0f));
            yield return new WaitForSeconds(0.3f);

            // run: moving +X, camera at +Z side
            _room.Motor.SetInputOverride(new Vector2(1f, 0f), false);
            yield return new WaitForSeconds(2.2f);
            yield return new WaitForEndOfFrame();
            Follow(cam, new Vector3(0f, 1.0f, 5.5f)); Shot(cam, "T14_anim_run");
            _room.Motor.ClearInputOverride();
            yield return new WaitForSeconds(1.0f);

            // jump + land sequence
            _room.Motor.QueueJump();
            int i = 0;
            float end = Time.time + 1.4f;
            while (Time.time < end)
            {
                yield return new WaitForEndOfFrame();
                if (_room.Motor.Velocity.y > 1f && i == 0) { Follow(cam, new Vector3(0f, 1.0f, 5.5f)); Shot(cam, "T14_anim_jump"); i = 1; }
                if (i == 1 && _room.Motor.Velocity.y < -2f) { Follow(cam, new Vector3(0f, 1.0f, 5.5f)); Shot(cam, "T14_anim_fall"); i = 2; }
                if (i == 2 && _room.Motor.IsGrounded) { Follow(cam, new Vector3(0f, 1.0f, 5.5f)); Shot(cam, "T14_anim_land"); i = 3; }
                yield return null;
            }
            Debug.Log("[T14] jump capture stage reached: " + i);

            // push a crate
            var crate = GameObject.CreatePrimitive(PrimitiveType.Cube);
            crate.name = "Crate"; crate.layer = 7;
            crate.transform.position = new Vector3(-22f, 0.5f, 0f);
            var rb = crate.AddComponent<Rigidbody>(); rb.mass = 20f; rb.constraints = RigidbodyConstraints.FreezeRotation;
            crate.AddComponent<PushableCrate>();
            _room.Motor.Teleport(new Vector3(-24f, 0.05f, 0f));
            _room.Motor.SetInputOverride(new Vector2(1f, 0f), false);
            yield return new WaitForSeconds(1.5f);
            yield return new WaitForEndOfFrame();
            Follow(cam, new Vector3(0f, 1.0f, 5.5f)); Shot(cam, "T14_anim_push");
            Debug.Log("[T14] push state Pushing=" + _anim.GetBool("Pushing") + " pushEffort=" + _anim.GetFloat("PushEffort"));
            for (int k = 0; k < 4; k++)
            {
                yield return new WaitForSeconds(0.25f);
                yield return new WaitForEndOfFrame();
                Follow(cam, new Vector3(0f, 1.0f, 5.5f)); Shot(cam, "T14_anim_push_" + k);
            }
            Debug.Log("[T14] crate x=" + crate.transform.position.x + " player x=" + _room.Player.transform.position.x);
            _room.Motor.ClearInputOverride();
            Object.Destroy(crate);
        }
    
        // Diagnostic: logs foot heights through a jump/land and stance-foot speed at several move speeds.
        [UnityTest]
        public IEnumerator Diag_T14_Feet()
        {
            yield return Setup();
            _room.Motor.Teleport(new Vector3(-25f, 0.05f, 0f));
            yield return new WaitForSeconds(0.5f);
            var lf = _anim.GetBoneTransform(HumanBodyBones.LeftFoot);
            var rf = _anim.GetBoneTransform(HumanBodyBones.RightFoot);
            var sb = new System.Text.StringBuilder("[T14diag] jump t,state,playerY,Lfoot,Rfoot,vy\n");
            _room.Motor.QueueJump();
            float t0 = Time.time;
            while (Time.time - t0 < 1.6f)
            {
                string st = "?";
                foreach (var n in new[] { "Locomotion", "JumpBegin", "Fall", "Land", "PickUp" }) if (In(n)) st = n;
                var tr = _anim.IsInTransition(0) ? "+" : "";
                sb.AppendFormat("{0:F2},{1}{2},{3:F2},{4:F2},{5:F2},{6:F1}\n", Time.time - t0, st, tr, _room.Player.transform.position.y, lf.position.y, rf.position.y, _room.Motor.Velocity.y);
                yield return null;
            }
            Debug.Log(sb.ToString());

            // stance foot speed (in player-local forward) at fixed Speed values: should equal ground speed when not sliding.
            var sb2 = new System.Text.StringBuilder("[T14diag] speed,maxFootBackSpeed(m/s)\n");
            foreach (var target in new[] { 1.0f, 2.0f, 3.5f, 5.5f, 7.5f, 9.0f })
            {
                // drive the animator directly so we sample exact blend positions
                _anim.SetFloat("Speed", target);
                var ctrl = _room.Player.GetComponentInChildren<SolidVisualController>(); ctrl.enabled = false;
                _anim.SetFloat("Speed", target);
                yield return new WaitForSeconds(0.6f);
                var root = _anim.transform;
                var T = new List<float>(); var Y = new List<float>[2] { new List<float>(), new List<float>() }; var Z = new List<float>[2] { new List<float>(), new List<float>() };
                float tEnd = Time.time + 1.8f;
                while (Time.time < tEnd)
                {
                    yield return null;
                    T.Add(Time.time);
                    Y[0].Add(lf.position.y); Y[1].Add(rf.position.y);
                    Z[0].Add(root.InverseTransformPoint(lf.position).z); Z[1].Add(root.InverseTransformPoint(rf.position).z);
                }
                var runs = new List<float>();
                for (int f = 0; f < 2; f++)
                {
                    float mn = 9f; foreach (var y in Y[f]) mn = Mathf.Min(mn, y);
                    int st = -1;
                    for (int k = 0; k <= T.Count; k++)
                    {
                        bool low = k < T.Count && Y[f][k] < mn + 0.035f;
                        if (low && st < 0) st = k;
                        if (!low && st >= 0)
                        {
                            int en = k - 1;
                            if (st > 0 && en - st >= 2 && k < T.Count) runs.Add((Z[f][st] - Z[f][en]) / (T[en] - T[st]));
                            st = -1;
                        }
                    }
                }
                runs.Sort();
                float best = runs.Count > 0 ? runs[runs.Count / 2] : 0f;
                sb2.AppendFormat("{0:F1},{1:F2}\n", target, best);
                ctrl.enabled = true;
            }
            Debug.Log(sb2.ToString());
        }

        /// <summary>C10: Robot_Rigged.fbx imports as a valid Humanoid and every required bone maps to the expected transform.</summary>
        [Test]
        public void RobotAvatar_IsValidHumanAndBonesMapped()
        {
            const string fbx = "Assets/Art/Models/Robot/Robot_Rigged.fbx";
            var imp = (ModelImporter)AssetImporter.GetAtPath(fbx);
            Assert.AreEqual(ModelImporterAnimationType.Human, imp.animationType, "rig type");
            Assert.AreEqual(ModelImporterAvatarSetup.CreateFromThisModel, imp.avatarSetup, "avatar source");
            Assert.IsFalse(imp.importAnimation, "animation import");
            Assert.AreEqual(ModelImporterMaterialImportMode.None, imp.materialImportMode, "material import");
            Avatar avatar = null;
            foreach (var o in AssetDatabase.LoadAllAssetsAtPath(fbx)) if (o is Avatar a) avatar = a;
            Assert.IsNotNull(avatar, "avatar sub-asset");
            Assert.IsTrue(avatar.isValid, "avatar.isValid");
            Assert.IsTrue(avatar.isHuman, "avatar.isHuman");

            Assert.AreSame(avatar, AssetDatabase.LoadAssetAtPath<GameObject>(VisualPath).GetComponent<Animator>().avatar, "visual prefab uses the Robot_Rigged avatar");
            var go = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(fbx));   // bare model: no player scripts
            try
            {
                var anim = go.GetComponent<Animator>() ?? go.AddComponent<Animator>();
                anim.avatar = avatar;
                var expect = new (HumanBodyBones bone, string name)[]
                {
                    (HumanBodyBones.Hips, "Hips"), (HumanBodyBones.Spine, "Spine"), (HumanBodyBones.Chest, "Chest"),
                    (HumanBodyBones.Neck, "Neck"), (HumanBodyBones.Head, "Head"),
                    (HumanBodyBones.LeftUpperArm, "LeftArm"), (HumanBodyBones.LeftLowerArm, "LeftForeArm"), (HumanBodyBones.LeftHand, "LeftHand"),
                    (HumanBodyBones.RightUpperArm, "RightArm"), (HumanBodyBones.RightLowerArm, "RightForeArm"), (HumanBodyBones.RightHand, "RightHand"),
                    (HumanBodyBones.LeftUpperLeg, "LeftUpLeg"), (HumanBodyBones.LeftLowerLeg, "LeftLeg"), (HumanBodyBones.LeftFoot, "LeftFoot"),
                    (HumanBodyBones.RightUpperLeg, "RightUpLeg"), (HumanBodyBones.RightLowerLeg, "RightLeg"), (HumanBodyBones.RightFoot, "RightFoot"),
                };
                foreach (var e in expect)
                {
                    var t = anim.GetBoneTransform(e.bone);
                    Assert.IsNotNull(t, e.bone + " unmapped");
                    Assert.AreEqual(e.name, t.name, e.bone + " mapped to the wrong bone");
                }
                Assert.IsNotNull(go.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == "EyeL"), "EyeL bone");
                Assert.IsNotNull(go.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == "EyeR"), "EyeR bone");
            }
            finally { Object.DestroyImmediate(go); }
        }
    }
}
