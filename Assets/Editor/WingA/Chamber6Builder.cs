using UnityEditor;
using UnityEngine;
using Stateless.World;

namespace Stateless.EditorTools
{
    /// <summary>
    /// Chamber 6 "Exit" (PLAN 3.6, T27): 4 m wide corridor, LevelExit trigger, WING B sign on the end wall.
    /// Chamber-local frame, origin = centre of the south edge at floor top. Pattern follows Chamber1Builder.
    /// </summary>
    public static class Chamber6Builder
    {
        public const string PrefabPath = "Assets/Prefabs/Chambers/Chamber_06_Exit.prefab";
        const float Depth = 6f;

        [MenuItem("Stateless/Build/Chamber 6")]
        public static void Build()
        {
            var root = new GameObject("Chamber_06_Exit");
            int envLayer = LayerMask.NameToLayer("Environment");

            // Floor tiles (visual only): full 12 m width, 3 rows.
            var shell = new GameObject("Shell");
            shell.transform.SetParent(root.transform, false);
            var floor = new GameObject("Floor").transform;
            floor.SetParent(shell.transform, false);
            for (int ix = 0; ix < 6; ix++)
                for (int iz = 0; iz < 3; iz++)
                {
                    string n = ((ix + iz) % 2 == 0) ? "Floor_Tile_A" : "Floor_Tile_B";
                    WingAKit.Place(n, floor, new Vector3(-5f + 2f * ix, 0f, -1f - 2f * iz), 0f, $"Tile_{ix}_{iz}");
                }

            // Floor and ceiling colliders (ceiling keeps Gas inside, PLAN 0.3).
            var fc = new GameObject("Floor_Collider") { layer = envLayer };
            fc.transform.SetParent(shell.transform, false);
            fc.transform.localPosition = new Vector3(0f, -0.25f, -Depth / 2f);
            fc.AddComponent<BoxCollider>().size = new Vector3(12f, 0.5f, Depth);

            var cc = new GameObject("Ceiling_Collider") { layer = envLayer };
            cc.transform.SetParent(shell.transform, false);
            cc.transform.localPosition = new Vector3(0f, 4.25f, -Depth / 2f);
            cc.AddComponent<BoxCollider>().size = new Vector3(12.5f, 0.5f, Depth);

            // Corridor side walls at x = +-2, three Wall_2m per side (yaw matches Shell's side walls).
            foreach (int side in new[] { 1, -1 })
            {
                float x = 2f * side, yaw = side > 0 ? -90f : 90f;
                var walls = new GameObject(side > 0 ? "Walls_East" : "Walls_West").transform;
                walls.SetParent(shell.transform, false);
                for (int i = 0; i < 3; i++)
                    WingAKit.Place("Wall_2m", walls, new Vector3(x, 0f, -1f - 2f * i), yaw, $"Wall_2m_{i}");
            }

            // End wall at z = -6 with the WING B sign on its south face.
            var end = new GameObject("Wall_End").transform;
            end.SetParent(shell.transform, false);
            WingAKit.Place("Wall_4m", end, new Vector3(0f, 0f, -Depth), 0f, "Wall_4m_End");

            // Checkpoint (index 5) and LevelExit trigger.
            var cp = WingAKit.Trigger("Checkpoint", root.transform, new Vector3(0f, 1.5f, -1.25f), new Vector3(4f, 3f, 1.5f));
            cp.AddComponent<Checkpoint>().ChamberIndex = 5;

            var exitGo = WingAKit.Trigger("LevelExit", root.transform, new Vector3(0f, 1.5f, -3f), new Vector3(3.5f, 3f, 1f));
            exitGo.AddComponent<LevelExit>();

            WingAKit.PlaceSign(root.transform, "SM_Sign_WingB", "Sign_WingB", new Vector3(0f, 2.2f, -5.74f));

            ChamberDressing.Apply(root, 5);
            WingAKit.SavePrefab(root, PrefabPath);
            AssetDatabase.SaveAssets();
            Debug.Log("[Chamber6Builder] built " + PrefabPath);
        }
    }
}
