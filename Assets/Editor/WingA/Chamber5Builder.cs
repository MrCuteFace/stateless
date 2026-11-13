using UnityEditor;
using UnityEngine;
using Stateless.World;

namespace Stateless.EditorTools
{
    /// <summary>Chamber 5 "Junction" (PLAN 3.5, T26): circuit room (slot, socket, live wire), loft (shutter, lever), fan, plate + rail crate, three-lamp blast door.</summary>
    public static class Chamber5Builder
    {
        public const string PrefabPath = "Assets/Prefabs/Chambers/Chamber_05_Junction.prefab";
        const float Depth = 16f;

        [MenuItem("Stateless/Build/Chamber 5")]
        public static void Build()
        {
            var root = new GameObject("Chamber_05_Junction");

            WingAKit.Shell(root.transform, Depth, includeSouthWall: false);
            root.transform.Find("Checkpoint").GetComponent<Checkpoint>().ChamberIndex = 4;
            var door = WingAKit.ExitDoor(root.transform, Depth);
            door.name = "Door_5";

            // Interior walls.
            var walls = new GameObject("Interior").transform;
            walls.SetParent(root.transform, false);
            WingAKit.Place("Wall_2m", walls, new Vector3(-5f, 0f, -6f), 0f, "Yard_Wall_W");
            WingAKit.Place("Wall_Slot_2m", walls, new Vector3(-3f, 0f, -6f), 0f, "Yard_Slot");
            WingAKit.Place("Wall_Glass_2m", walls, new Vector3(3f, 0f, -6f), 0f, "Yard_Glass_A");
            WingAKit.Place("Wall_Glass_2m", walls, new Vector3(5f, 0f, -6f), 0f, "Yard_Glass_B");
            WingAKit.Place("Wall_Glass_2m", walls, new Vector3(-2f, 0f, -7f), 90f, "Circuit_Glass_A");
            WingAKit.Place("Wall_Glass_2m", walls, new Vector3(-2f, 0f, -9f), 90f, "Circuit_Glass_B");
            WingAKit.Place("Pillar", walls, new Vector3(-2f, 0f, -6f), 0f, "Pillar_C1");
            WingAKit.Place("Pillar", walls, new Vector3(-2f, 0f, -10f), 0f, "Pillar_C2");
            WingAKit.Place("Wall_2m", walls, new Vector3(2f, 0f, -7f), 90f, "Loft_Wall");
            WingAKit.Place("Wall_Vent_2m", walls, new Vector3(2f, 0f, -9f), 90f, "Loft_Vent");
            WingAKit.Place("Pillar", walls, new Vector3(2f, 0f, -6f), 0f, "Pillar_L1");
            WingAKit.Place("Pillar", walls, new Vector3(2f, 0f, -10f), 0f, "Pillar_L2");
            WingAKit.Place("Wall_4m", walls, new Vector3(-4f, 0f, -10f), 0f, "Ante_Wall_W");
            WingAKit.Place("Wall_4m", walls, new Vector3(4f, 0f, -10f), 0f, "Ante_Wall_E");

            WingAKit.Place("Loft_35", root.transform, new Vector3(4f, 0f, -8f), 0f, "LoftBlock_5");

            var plate = WingAKit.Place<PressurePlate>("PressurePlate", root.transform, new Vector3(2.3f, 0f, -3f), 0f, "Plate_5");
            var crate = WingAKit.Place<CrateRail>("Crate_Rail", root.transform, new Vector3(-2.5f, 0.975f, -3f), 0f, "Crate_5");
            WingAKit.SetValue(crate, "worldAxis", new Vector3(1f, 0f, 0f));
            WingAKit.SetValue(crate, "minOffset", 0f);
            WingAKit.SetValue(crate, "maxOffset", 5.0f);
            var rails = new GameObject("Rail").transform;
            rails.SetParent(root.transform, false);
            foreach (float x in new[] { -2f, 0f, 2f })
                WingAKit.Place("Rail_2m", rails, new Vector3(x, 0f, -3f), 0f, "Rail_2m_" + x);

            var socket = WingAKit.Place<LiquidSocket>("LiquidSocket", root.transform, new Vector3(-4f, 0f, -7.9f), 0f, "Socket_5");
            WingAKit.SetValue(socket, "latching", true);

            var wire = WingAKit.Place<HazardZone>("LiveWire", root.transform, new Vector3(-4f, 0f, -9.45f), 0f, "Wire_5");
            var wbc = wire.GetComponent<BoxCollider>();
            wbc.center = new Vector3(0f, 0.3f, 0f);
            wbc.size = new Vector3(3.5f, 0.6f, 0.5f);

            var shutter = WingAKit.Place<SlidingDoor>("VentShutter", root.transform, new Vector3(1.65f, 3.2f, -9f), 90f, "Shutter_5");
            WingAKit.SetValue(shutter, "slideDistance", -1.3f);

            var fan = WingAKit.Place<DraftZone>("CeilingFan", root.transform, new Vector3(0f, 4f, -8.6f), 0f, "Fan_5");
            var fbc = fan.GetComponent<BoxCollider>();
            fbc.center = new Vector3(0f, -2f, 0f);
            fbc.size = new Vector3(3.5f, 4f, 2.8f);
            WingAKit.SetValue(fan, "startRunning", false);

            var lever = WingAKit.Place<ReleaseLever>("Lever", root.transform, new Vector3(4f, 2.5f, -8f), 0f, "Lever_5");
            var lbc = lever.GetComponent<BoxCollider>();
            lbc.center = new Vector3(0f, 0.7f, 0f);
            lbc.size = new Vector3(1.6f, 1.4f, 1.6f);
            WingAKit.SetValue(lever, "latching", true);

            WingAKit.Gate(root.transform, "Gate_Vent_5", SignalGate.Mode.All, new SignalSource[] { socket }, shutter);
            WingAKit.Gate(root.transform, "Gate_Fan_5", SignalGate.Mode.All, new SignalSource[] { plate }, fan);
            WingAKit.Gate(root.transform, "Gate_Blast_5", SignalGate.Mode.All, new SignalSource[] { plate, socket, lever }, door);

            // Three lamps above the blast door, one per condition: plate (orange), circuit (cyan), lever (violet).
            Lamp(root.transform, "Lamp_5A", 1f, plate, new Color(1f, 0x9B / 255f, 0x2F / 255f));
            Lamp(root.transform, "Lamp_5B", 0f, socket, new Color(0x25 / 255f, 0xC8 / 255f, 0xF2 / 255f));
            Lamp(root.transform, "Lamp_5C", -1f, lever, new Color(0.68f, 0.45f, 1f));

            WingAKit.Cable(root.transform, "Cable_5A", plate,
                new Vector2(2.3f, -4.3f), new Vector2(2.3f, -5.5f), new Vector2(0.5f, -5.5f), new Vector2(0.5f, -8.6f));
            WingAKit.Cable(root.transform, "Cable_5B", plate,
                new Vector2(0.5f, -5.5f), new Vector2(0.5f, -15.5f));
            WingAKit.Cable(root.transform, "Cable_5C", socket,
                new Vector2(-1.6f, -7.9f), new Vector2(-1.6f, -9.0f));

            ChamberDressing.Apply(root, 4);
            WingAKit.SavePrefab(root, PrefabPath);
            AssetDatabase.SaveAssets();
            Debug.Log("[Chamber5Builder] built " + PrefabPath);
        }

        const float LampEmissionGain = 1.35f; // E1: was 1.0, the three condition lamps were hard to read

        static void Lamp(Transform root, string name, float x, SignalSource source, Color tint)
        {
            var lamp = WingAKit.Place<SignalLamp>("IndicatorLamp", root, new Vector3(x, 3.4f, -15.74f), 0f, name);
            WingAKit.SetRef(lamp, "source", source);
            lamp.transform.localScale = Vector3.one * 1.6f; // E1: the three condition lamps were tiny at camera distance
            // T37 P5: tint is an sRGB hex colour; emission is linear HDR. Feeding sRGB values straight in (x1.6) saturated
            // orange to yellow and violet to pink. Convert to linear and keep the multiplier low so the hue holds.
            WingAKit.SetValue(lamp, "onEmission", tint.linear * LampEmissionGain);
            var light = lamp.GetComponentInChildren<Light>();
            if (light != null) WingAKit.SetValue(light, "m_Color", tint);
        }
    }
}
