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
                PrefabUtility.SaveAsPrefabAsset(go, OutDir + name + ".prefab");
                Object.DestroyImmediate(go);
            }
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("[KitPrefabBuilder] structure prefabs built");
        }
    }
}
