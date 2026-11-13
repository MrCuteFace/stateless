using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace Stateless.EditorTools
{
    /// <summary>Builds Assets/Prefabs/Kit/*.prefab from the structural FBX (PLAN T09, table 5.2).
    /// Colliders come from the PLAN table, never from the meshes.</summary>
    public static class KitPrefabBuilder
    {
        const string FbxDir = "Assets/Art/Kit/Structure/";
        const string OutDir = "Assets/Prefabs/Kit/";

        struct Box
        {
            public Vector3 C, S;
            public Box(float cx, float cy, float cz, float sx, float sy, float sz) { C = new Vector3(cx, cy, cz); S = new Vector3(sx, sy, sz); }
        }

        static readonly Dictionary<string, Box[]> Colliders = new Dictionary<string, Box[]>
        {
            { "SM_Wall_2m", new[] { new Box(0, 2, 0, 2, 4, 0.5f) } },
            { "SM_Wall_4m", new[] { new Box(0, 2, 0, 4, 4, 0.5f) } },
            { "SM_Wall_Door_4m", new[] { new Box(-1.5f, 2, 0, 1, 4, 0.5f), new Box(1.5f, 2, 0, 1, 4, 0.5f), new Box(0, 3.5f, 0, 2, 1, 0.5f) } },
            { "SM_Wall_Slot_2m", new[] { new Box(-0.9f, 2, 0, 0.2f, 4, 0.5f), new Box(0.9f, 2, 0, 0.2f, 4, 0.5f), new Box(0, 2.35f, 0, 1.6f, 3.3f, 0.5f) } },
            { "SM_Wall_Vent_2m", new[] { new Box(-0.9f, 2, 0, 0.2f, 4, 0.5f), new Box(0.9f, 2, 0, 0.2f, 4, 0.5f), new Box(0, 1.3f, 0, 1.6f, 2.6f, 0.5f), new Box(0, 3.9f, 0, 1.6f, 0.2f, 0.5f) } },
            { "SM_Wall_Glass_2m", new[] { new Box(0, 2, 0, 2, 4, 0.5f) } },
            { "SM_Pillar", new[] { new Box(0, 2, 0, 0.6f, 4, 0.6f) } },
            { "SM_Floor_Tile_A", new Box[0] },
            { "SM_Floor_Tile_B", new Box[0] },
            { "SM_Pedestal_2", new[] { new Box(0, 1.25f, 0, 2, 2.5f, 2) } },
            { "SM_Loft_35", new[] { new Box(0, 1.25f, 0, 3.5f, 2.5f, 3.5f) } },
            { "SM_Plinth", new[] { new Box(0, 0.25f, 0, 0.6f, 0.5f, 0.6f) } },
        };

        [MenuItem("Stateless/Build/Kit Prefabs")]
        public static void BuildStructure()
        {
            Directory.CreateDirectory(OutDir.TrimEnd('/'));
            int envLayer = LayerMask.NameToLayer("Environment");
            foreach (var kv in Colliders)
            {
                string fbx = FbxDir + kv.Key + ".fbx";
                var src = AssetDatabase.LoadAssetAtPath<GameObject>(fbx);
                if (src == null) { Debug.LogError("[KitPrefabBuilder] missing " + fbx); continue; }
                var mf = src.GetComponentInChildren<MeshFilter>();
                var mr = src.GetComponentInChildren<MeshRenderer>();
                if (mf == null || mr == null) { Debug.LogError("[KitPrefabBuilder] no mesh in " + fbx); continue; }

                string name = kv.Key.Substring(3);
                var go = new GameObject(name) { layer = envLayer };
                go.AddComponent<MeshFilter>().sharedMesh = mf.sharedMesh;
                go.AddComponent<MeshRenderer>().sharedMaterials = mr.sharedMaterials;
                foreach (var b in kv.Value)
                {
                    var bc = go.AddComponent<BoxCollider>();
                    bc.center = b.C; bc.size = b.S;
                }
                // E1: the door wall (lintel, pillars, baked lamp housings) is seen from the NEXT chamber through the open doorway, where the
                // thin camera cast passes through the gap and never touches it, so it veiled the player at spawn. The marker tests its bounds
                // with padding instead, like the blast door and lamps.
                if (kv.Key == "SM_Wall_Door_4m") go.AddComponent<Stateless.Cameras.FadeWithEnvironment>();
                PrefabUtility.SaveAsPrefabAsset(go, OutDir + name + ".prefab");
                Object.DestroyImmediate(go);
            }
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("[KitPrefabBuilder] structure prefabs built");
        }

        // ---- T33: props -------------------------------------------------------------------------------
        const string PropFbxDir = "Assets/Art/Kit/Props/";

        // name, floor-standing (gets a BoxCollider on layer Environment), has practical Point light
        static readonly (string fbx, string prefab, bool collider, bool light)[] Props =
        {
            ("SM_WallLight", "WallLight", false, true),
            ("SM_Pipe_2m", "Pipe_2m", false, false),
            ("SM_Pipe_Elbow", "Pipe_Elbow", false, false),
            ("SM_Pipe_Bracket", "Pipe_Bracket", false, false),
            ("SM_CableTray_2m", "CableTray_2m", false, false),
            ("SM_Console", "Console", true, false),
            ("SM_Canister", "Canister", true, false),
            ("SM_Locker", "Locker", true, false),
            ("SM_Barrier", "Barrier", true, false),
            ("SM_HazardStripe_2m", "HazardStripe_2m", false, false),
        };

        [MenuItem("Stateless/Build/Prop Prefabs")]
        public static void BuildProps()
        {
            Directory.CreateDirectory(OutDir.TrimEnd('/'));
            int envLayer = LayerMask.NameToLayer("Environment");
            foreach (var (fbxName, prefab, collider, light) in Props)
            {
                var src = AssetDatabase.LoadAssetAtPath<GameObject>(PropFbxDir + fbxName + ".fbx");
                if (src == null) { Debug.LogError("[KitPrefabBuilder] missing prop " + fbxName); continue; }
                var mf = src.GetComponentInChildren<MeshFilter>();
                var mr = src.GetComponentInChildren<MeshRenderer>();
                if (mf == null || mr == null) { Debug.LogError("[KitPrefabBuilder] no mesh in " + fbxName); continue; }

                var go = new GameObject(prefab) { layer = envLayer };
                go.AddComponent<MeshFilter>().sharedMesh = mf.sharedMesh;
                var r = go.AddComponent<MeshRenderer>();
                r.sharedMaterials = mr.sharedMaterials;
                if (prefab == "HazardStripe_2m") r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                if (collider)
                {
                    var bc = go.AddComponent<BoxCollider>();
                    bc.center = mf.sharedMesh.bounds.center;
                    bc.size = mf.sharedMesh.bounds.size;
                }
                if (light)
                {
                    var lg = new GameObject("PracticalLight") { layer = envLayer };
                    lg.transform.SetParent(go.transform, false);
                    lg.transform.localPosition = new Vector3(0f, 0f, 0.5f);
                    var l = lg.AddComponent<Light>();
                    l.type = LightType.Point;
                    ColorUtility.TryParseHtmlString("#FFF2D6", out var c);
                    l.color = c; l.intensity = 2.5f; l.range = 7f; l.shadows = LightShadows.None;
                }
                PrefabUtility.SaveAsPrefabAsset(go, OutDir + prefab + ".prefab");
                Object.DestroyImmediate(go);
            }
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("[KitPrefabBuilder] prop prefabs built");
        }
    }
}
