using UnityEditor;
using UnityEngine;
using Stateless.World;

namespace Stateless.EditorTools
{
    /// <summary>
    /// Chamber 1 "Intake" (PLAN 3.1, T22): plate, rail crate, exit door. Every position below comes from the
    /// PLAN 3.1 table; chamber-local frame, origin = centre of the south edge at floor top.
    /// Pattern for the other chambers: Shell -> set checkpoint index -> place puzzle prefabs -> override fields
    /// -> gates -> cables -> signs -> SavePrefab.
    /// </summary>
    public static class Chamber1Builder
    {
        public const string PrefabPath = "Assets/Prefabs/Chambers/Chamber_01_Intake.prefab";
        const float Depth = 10f;

        [MenuItem("Stateless/Build/Chamber 1")]
        public static void Build()
        {
            var root = new GameObject("Chamber_01_Intake");

            WingAKit.Shell(root.transform, Depth, includeSouthWall: true);
            root.transform.Find("Checkpoint").GetComponent<Checkpoint>().ChamberIndex = 0;
            var door = WingAKit.ExitDoor(root.transform, Depth);
            door.name = "Door_1";

            var plate = WingAKit.Place<PressurePlate>("PressurePlate", root.transform, new Vector3(-4.2f, 0f, -4f), 0f, "Plate_1");

            var crate = WingAKit.Place<CrateRail>("Crate_Rail", root.transform, new Vector3(3.0f, 0.975f, -4f), 0f, "Crate_1");
            WingAKit.SetValue(crate, "worldAxis", new Vector3(-1f, 0f, 0f));
            WingAKit.SetValue(crate, "minOffset", 0f);
            WingAKit.SetValue(crate, "maxOffset", 7.7f);

            var rails = new GameObject("Rail").transform;
            rails.SetParent(root.transform, false);
            foreach (float x in new[] { 2f, 0f, -2f, -4f })
                WingAKit.Place("Rail_2m", rails, new Vector3(x, 0f, -4f), 0f, "Rail_2m_" + x);

            var lamp = WingAKit.Place<SignalLamp>("IndicatorLamp", root.transform, new Vector3(0f, 3.5f, -9.74f), 0f, "Lamp_1A");
            WingAKit.Gate(root.transform, "Gate_Exit_1", SignalGate.Mode.All, new SignalSource[] { plate }, door, lamp);

            // Plate -> north along x = -4.2 -> east to the door frame (x, z pairs).
            WingAKit.Cable(root.transform, "Cable_1", plate,
                new Vector2(-4.2f, -5.3f), new Vector2(-4.2f, -9.2f), new Vector2(-1.5f, -9.2f));

            PlaceSign(root.transform, "SM_Sign_1", "Sign_1", new Vector3(4.5f, 2.2f, -9.74f));

            WingAKit.SavePrefab(root, PrefabPath);
            AssetDatabase.SaveAssets();
            Debug.Log("[Chamber1Builder] built " + PrefabPath);
        }

        /// <summary>Signs have no kit prefab: instance the FBX directly (pivot = back plate, face toward +Z = south).</summary>
        static void PlaceSign(Transform parent, string fbx, string name, Vector3 localPos)
        {
            var src = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Art/Kit/Props/" + fbx + ".fbx");
            var go = (GameObject)PrefabUtility.InstantiatePrefab(src, parent);
            go.name = name;
            go.transform.localPosition = localPos;
            go.transform.localRotation = Quaternion.identity;
        }
    }
}
