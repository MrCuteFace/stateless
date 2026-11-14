using UnityEditor;
using UnityEngine;
using Stateless.World;

namespace Stateless.EditorTools
{
    /// <summary>Chamber 4 "Relay" (PLAN 3.4, T25): glass cage with slot + vent, heater at the slot mouth, lever, fuse and fuse socket.</summary>
    public static class Chamber4Builder
    {
        public const string PrefabPath = "Assets/Prefabs/Chambers/Chamber_04_Relay.prefab";
        const float Depth = 12f;

        [MenuItem("Stateless/Build/Chamber 4")]
        public static void Build()
        {
            var root = new GameObject("Chamber_04_Relay");

            WingAKit.Shell(root.transform, Depth, includeSouthWall: false);
            root.transform.Find("Checkpoint").GetComponent<Checkpoint>().ChamberIndex = 3;
            var door = WingAKit.ExitDoor(root.transform, Depth);
            door.name = "Door_4";

            // Cage: south wall z = -8 (slot x -5, vent x -3), inner glass wall x = -2.
            var cage = new GameObject("Cage").transform;
            cage.SetParent(root.transform, false);
            WingAKit.Place("Wall_Slot_2m", cage, new Vector3(-5f, 0f, -8f), 0f, "Cage_Slot");
            WingAKit.Place("Wall_Vent_2m", cage, new Vector3(-3f, 0f, -8f), 0f, "Cage_Vent");
            WingAKit.Place("Wall_Glass_2m", cage, new Vector3(-2f, 0f, -9f), 90f, "Cage_Glass_A");
            WingAKit.Place("Wall_Glass_2m", cage, new Vector3(-2f, 0f, -11f), 90f, "Cage_Glass_B");
            WingAKit.Place("Pillar", cage, new Vector3(-2f, 0f, -8f), 0f, "Cage_Pillar");
            // E2: from the south the 4 m cage front (slot/vent walls and the corner pillar) sat between the camera and the Gas player inside the cage
            // (its pale top and face read as a white box over the cloud). Fade them with the markers when they cover the player.
            foreach (var n in new[] { "Cage_Slot", "Cage_Vent", "Cage_Pillar" })
            {
                var fade = cage.Find(n).gameObject.AddComponent<Stateless.Cameras.FadeWithEnvironment>();
                WingAKit.SetValue(fade, "padding", 0.5f);
            }

            // Heater strip across the slot mouth (starts active, powered = off).
            var heater = WingAKit.Place<HazardZone>("HeaterCoil", root.transform, new Vector3(-4.675f, 0f, -6.55f), 0f, "Heater_4");
            var hbc = heater.GetComponent<BoxCollider>();
            hbc.center = new Vector3(0f, 0.25f, 0f);
            hbc.size = new Vector3(2.15f, 0.5f, 2.4f);
            WingAKit.SetValue(heater, "invertPower", true);
            WingAKit.SetValue(heater, "startActive", true);

            var lever = WingAKit.Place<ReleaseLever>("Lever", root.transform, new Vector3(-4.5f, 0f, -11.2f), 0f, "Lever_4");
            var lbc = lever.GetComponent<BoxCollider>();
            lbc.center = new Vector3(0f, 1f, 0f);
            lbc.size = new Vector3(1.2f, 2f, 1.0f);
            WingAKit.SetValue(lever, "latching", true);
            WingAKit.Gate(root.transform, "Gate_Heater_4", SignalGate.Mode.All, new SignalSource[] { lever }, heater);

            WingAKit.Place("Plinth", root.transform, new Vector3(-3.6f, 0f, -10.2f), 0f, "Plinth_4");
            WingAKit.Place<Carryable>("Fuse", root.transform, new Vector3(-3.6f, 0.75f, -10.2f), 0f, "Fuse_4");

            var fsock = WingAKit.Place<DoorSocket>("FuseSocket", root.transform, new Vector3(3f, 0f, -11.0f), 0f, "FuseSocket_4");
            WingAKit.SetValue(fsock, "latching", true);

            var lamp = WingAKit.Place<SignalLamp>("IndicatorLamp", root.transform, new Vector3(0f, 3.5f, -11.74f), 0f, "Lamp_4A");
            WingAKit.Gate(root.transform, "Gate_Exit_4", SignalGate.Mode.All, new SignalSource[] { fsock }, door, lamp);

            WingAKit.Cable(root.transform, "Cable_4A", lever,
                new Vector2(-4.5f, -11.5f), new Vector2(-5.5f, -11.5f), new Vector2(-5.5f, -8.3f));
            WingAKit.Cable(root.transform, "Cable_4B", fsock,
                new Vector2(2.0f, -11.5f), new Vector2(1.5f, -11.5f));

            WingAKit.PlaceSign(root.transform, "SM_Sign_E", "Sign_E", new Vector3(-3.6f, 1.6f, -11.74f));
            WingAKit.PlaceSign(root.transform, "SM_Sign_Q", "Sign_Q", new Vector3(3f, 2.4f, -11.74f));

            ChamberDressing.Apply(root, 3);
            WingAKit.SavePrefab(root, PrefabPath);
            AssetDatabase.SaveAssets();
            Debug.Log("[Chamber4Builder] built " + PrefabPath);
        }
    }
}
