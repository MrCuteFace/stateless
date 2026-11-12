using System.Linq;
using UnityEditor;
using UnityEngine;
using Stateless.Player;

namespace Stateless.EditorTools
{
    public static class PlayerBuilder
    {
        public const string RobotFbx = "Assets/Art/Models/Robot/Robot_Base.fbx";
        public const string RobotTex = "Assets/Art/Models/Robot/Textures/texture_0.png";
        public const string RobotMat = "Assets/Art/Materials/M_Robot.mat";
        public const string VisualPrefab = "Assets/Prefabs/Player/Visual_Solid_Robot.prefab";
        const float TargetHeight = 1.65f;

        [MenuItem("Stateless/Build/Robot Visual")]
        public static void BuildSolidVisual()
        {
            // Material
            var mat = AssetDatabase.LoadAssetAtPath<Material>(RobotMat);
            var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(RobotTex);
            mat.SetTexture("_BaseMap", tex);
            mat.SetColor("_BaseColor", Color.white);
            mat.SetFloat("_Smoothness", 0.6f);
            mat.SetFloat("_Metallic", 0f);
            EditorUtility.SetDirty(mat);

            var fbx = AssetDatabase.LoadAssetAtPath<GameObject>(RobotFbx);
            var avatar = AssetDatabase.LoadAllAssetsAtPath(RobotFbx).OfType<Avatar>().First();

            var root = new GameObject("Visual_Solid");
            var model = (GameObject)PrefabUtility.InstantiatePrefab(fbx);
            model.name = "Robot";
            model.transform.SetParent(root.transform, false);
            foreach (var r in model.GetComponentsInChildren<Renderer>(true))
            {
                var mats = r.sharedMaterials;
                for (int i = 0; i < mats.Length; i++) mats[i] = mat;
                r.sharedMaterials = mats;
            }

            var b = RendererBounds(model);
            float s = TargetHeight / b.size.y;
            model.transform.localScale = Vector3.one * s;
            b = RendererBounds(model);
            // root is at origin; shift so min y = 0 and centre x/z
            model.transform.localPosition = new Vector3(-b.center.x, -b.min.y, -b.center.z);
            // SkinnedMeshRenderer bounds do not match the animated pose: measured from a side-on screenshot
            // in play mode (idle), the robot stood 1.82 m tall at the scale above with feet on y=0.
            // Rescale about the root so the animated idle height is TargetHeight.
            const float IdleCalibration = TargetHeight / 1.82f;
            model.transform.localScale *= IdleCalibration;
            model.transform.localPosition *= IdleCalibration;

            var anim = root.AddComponent<Animator>();
            anim.avatar = avatar;
            anim.applyRootMotion = false;
            anim.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            root.AddComponent<SolidVisualController>();

            var head = anim.GetBoneTransform(HumanBodyBones.Head);
            if (head == null) head = model.transform;
            var lg = new GameObject("VisorGlow");
            lg.transform.SetParent(head, false);
            var l = lg.AddComponent<Light>();
            l.type = LightType.Point;
            ColorUtility.TryParseHtmlString("#39E6FF", out var c);
            l.color = c; l.intensity = 1.5f; l.range = 1.5f; l.shadows = LightShadows.None;

            System.IO.Directory.CreateDirectory("Assets/Prefabs/Player");
            PrefabUtility.SaveAsPrefabAsset(root, VisualPrefab);
            Object.DestroyImmediate(root);
            AssetDatabase.SaveAssets();
        }

        public static Bounds RendererBounds(GameObject go)
        {
            // True bounds from baked skinned vertices (SkinnedMeshRenderer.bounds is the padded local bounds and lies).
            bool first = true; Bounds b = new Bounds();
            var tmp = new Mesh();
            foreach (var r in go.GetComponentsInChildren<Renderer>())
            {
                if (r is SkinnedMeshRenderer smr)
                {
                    smr.BakeMesh(tmp, true);
                    var m = smr.transform.localToWorldMatrix;
                    foreach (var v in tmp.vertices)
                    {
                        var w = m.MultiplyPoint3x4(v);
                        if (first) { b = new Bounds(w, Vector3.zero); first = false; } else b.Encapsulate(w);
                    }
                }
                else { if (first) { b = r.bounds; first = false; } else b.Encapsulate(r.bounds); }
            }
            Object.DestroyImmediate(tmp);
            return b;
        }
    }
}
