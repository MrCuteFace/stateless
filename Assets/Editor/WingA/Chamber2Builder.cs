using UnityEditor;
using UnityEngine;
using Stateless.World;

namespace Stateless.EditorTools
{
    /// <summary>Chamber 2 "Seepage" (PLAN 3.2, T23): divider with a Liquid slot, drain gutter, socket, exit door.</summary>
    public static class Chamber2Builder
    {
        public const string PrefabPath = "Assets/Prefabs/Chambers/Chamber_02_Seepage.prefab";
        const float Depth = 12f;

        [MenuItem("Stateless/Build/Chamber 2")]
        public static void Build()
        {
            var root = new GameObject("Chamber_02_Seepage");

            WingAKit.Shell(root.transform, Depth, includeSouthWall: false);
            root.transform.Find("Checkpoint").GetComponent<Checkpoint>().ChamberIndex = 1;
            var door = WingAKit.ExitDoor(root.transform, Depth);
            door.name = "Door_2";

            // Divider at z = -6, full height. Listed screen-left (x = +5) to screen-right (x = -5).
            var div = new GameObject("Divider").transform;
            div.SetParent(root.transform, false);
            WingAKit.Place("Wall_Glass_2m", div, new Vector3(5f, 0f, -6f), 0f, "Divider_Glass_E");
            WingAKit.Place("Wall_Slot_2m", div, new Vector3(3f, 0f, -6f), 0f, "Divider_Slot");
            WingAKit.Place("Wall_2m", div, new Vector3(1f, 0f, -6f), 0f, "Divider_Wall_A");
            WingAKit.Place("Wall_2m", div, new Vector3(-1f, 0f, -6f), 0f, "Divider_Wall_B");
            WingAKit.Place("Wall_Glass_2m", div, new Vector3(-3f, 0f, -6f), 0f, "Divider_Glass_W1");
            WingAKit.Place("Wall_Glass_2m", div, new Vector3(-5f, 0f, -6f), 0f, "Divider_Glass_W2");

            // Drain gutter: one FloorDrain whose trigger is stretched to 1.0 x 0.4 x 3.75, plus two extra grate meshes end to end.
            var drain = WingAKit.Place("FloorDrain", root.transform, new Vector3(0.5f, 0f, -8.125f), 0f, "Drain_2");
            var bc = drain.GetComponent<BoxCollider>();
            bc.center = new Vector3(0f, 0.2f, 0f);
            bc.size = new Vector3(1f, 0.4f, 3.75f);
            var mesh = drain.transform.Find("Mesh");
            foreach (float dz in new[] { -1.25f, 1.25f })
            {
                var extra = Object.Instantiate(mesh.gameObject, drain.transform);
                extra.name = "Mesh_" + (dz < 0 ? "N" : "S");
                extra.transform.localPosition = mesh.localPosition + new Vector3(0f, 0f, dz);
                extra.transform.localRotation = mesh.localRotation;
                extra.transform.localScale = mesh.localScale;
            }

            var socket = WingAKit.Place<LiquidSocket>("LiquidSocket", root.transform, new Vector3(-4f, 0f, -8f), 0f, "Socket_2");

            var lamp = WingAKit.Place<SignalLamp>("IndicatorLamp", root.transform, new Vector3(0f, 3.5f, -11.74f), 0f, "Lamp_2A");
            WingAKit.Gate(root.transform, "Gate_Exit_2", SignalGate.Mode.All, new SignalSource[] { socket }, door, lamp);

            WingAKit.Cable(root.transform, "Cable_2", socket,
                new Vector2(-4f, -9.1f), new Vector2(-4f, -11.2f), new Vector2(-1.5f, -11.2f));

            WingAKit.PlaceSign(root.transform, "SM_Sign_2", "Sign_2", new Vector3(3f, 1.6f, -5.74f));

            ChamberDressing.Apply(root, 1);
            WingAKit.SavePrefab(root, PrefabPath);
            AssetDatabase.SaveAssets();
            Debug.Log("[Chamber2Builder] built " + PrefabPath);
        }
    }
}
