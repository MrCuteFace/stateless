using UnityEditor;
using UnityEngine;
using Stateless.World;

namespace Stateless.EditorTools
{
    /// <summary>Chamber 3 "Updraft" (PLAN 3.3, T24): vent divider, fan draft over a cooling grate, lever on a pedestal, exit door.</summary>
    public static class Chamber3Builder
    {
        public const string PrefabPath = "Assets/Prefabs/Chambers/Chamber_03_Updraft.prefab";
        const float Depth = 12f;

        [MenuItem("Stateless/Build/Chamber 3")]
        public static void Build()
        {
            var root = new GameObject("Chamber_03_Updraft");

            WingAKit.Shell(root.transform, Depth, includeSouthWall: false);
            root.transform.Find("Checkpoint").GetComponent<Checkpoint>().ChamberIndex = 2;
            var door = WingAKit.ExitDoor(root.transform, Depth);
            door.name = "Door_3";

            // Divider at z = -5, full height; the vent (x 0.2..1.8, y 2.6..3.8) is the only opening.
            var div = new GameObject("Divider").transform;
            div.SetParent(root.transform, false);
            foreach (float x in new[] { 5f, 3f, -1f, -3f, -5f })
                WingAKit.Place("Wall_2m", div, new Vector3(x, 0f, -5f), 0f, "Divider_Wall_" + x);
            WingAKit.Place("Wall_Vent_2m", div, new Vector3(1f, 0f, -5f), 0f, "Divider_Vent");

            WingAKit.Place("Pedestal_2", root.transform, new Vector3(4f, 0f, -10.75f), 0f, "Pedestal_3");
            // E1: the pedestal top is white-ish and swallowed the Gas cloud at the lever; a dark floor tile on top gives it a backdrop.
            WingAKit.Place("Floor_Tile_B", root.transform, new Vector3(4f, 2.505f, -10.75f), 0f, "PedestalTop_3");

            var lever = WingAKit.Place<ReleaseLever>("Lever", root.transform, new Vector3(4f, 2.5f, -10.75f), 0f, "Lever_3");
            var lbc = lever.GetComponent<BoxCollider>();
            lbc.center = new Vector3(0f, 0.7f, 0f);
            lbc.size = new Vector3(1.6f, 1.4f, 1.6f);
            WingAKit.SetValue(lever, "latching", true);

            // Fan at the ceiling; draft box centre (3, 2, -8), size 3 x 4 x 3 (local centre y = -2 from the fan origin).
            var fan = WingAKit.Place<DraftZone>("CeilingFan", root.transform, new Vector3(3f, 4f, -8f), 0f, "Fan_3");
            var fbc = fan.GetComponent<BoxCollider>();
            fbc.center = new Vector3(0f, -2f, 0f);
            fbc.size = new Vector3(3f, 4f, 3f);

            var cooler = WingAKit.Place("CoolingGrate", root.transform, new Vector3(3f, 0f, -8f), 0f, "Cooler_3");
            var cbc = cooler.GetComponent<BoxCollider>();
            cbc.center = new Vector3(0f, 0.3f, 0f);
            cbc.size = new Vector3(3f, 0.6f, 3f);

            var lamp = WingAKit.Place<SignalLamp>("IndicatorLamp", root.transform, new Vector3(0f, 3.5f, -11.74f), 0f, "Lamp_3A");
            WingAKit.Gate(root.transform, "Gate_Exit_3", SignalGate.Mode.All, new SignalSource[] { lever }, door, lamp);

            WingAKit.Cable(root.transform, "Cable_3", lever,
                new Vector2(2.9f, -10.75f), new Vector2(2.9f, -11.4f), new Vector2(1.5f, -11.4f));

            WingAKit.PlaceSign(root.transform, "SM_Sign_3", "Sign_3", new Vector3(1f, 1.6f, -4.74f));
            WingAKit.PlaceSign(root.transform, "SM_Sign_Space", "Sign_Space", new Vector3(-1f, 1.6f, -4.74f));

            ChamberDressing.Apply(root, 2);
            // E2: the wall lights beside the pedestal lit the lever wall to pure white and blew the Gas cloud out there; dim and shorten them.
            foreach (var l in root.GetComponentsInChildren<Light>(true))
            {
                var lp = root.transform.InverseTransformPoint(l.transform.position);
                if (Mathf.Abs(lp.x - 4f) < 4.5f && lp.z < -8f) { l.intensity *= 0.15f; l.range = Mathf.Min(l.range, 4f); }
            }
            // E3: C3 wall glare. (a) dimmer warm fixture emissive on the wall lights near the pedestal, (b) mid-grey accent panel + dark trim band
            // on the north wall directly behind the pedestal, so the white wall no longer competes with the Gas cloud.
            var dimLight = GetOrMakeMat("M_LightWarmDim", "#FFC27A", 0.9f, "#FFB066", 1.1f);
            foreach (var mr in root.GetComponentsInChildren<MeshRenderer>(true))
            {
                bool isWl = false; for (var t = mr.transform; t != null && t != root.transform; t = t.parent) if (t.name.StartsWith("WallLight_")) { isWl = true; break; }
                if (!isWl) continue;
                var lp = root.transform.InverseTransformPoint(mr.transform.position);
                if (!(Mathf.Abs(lp.x - 4f) < 4.5f && lp.z < -8f)) continue;
                var mats = mr.sharedMaterials; bool ch = false;
                for (int i = 0; i < mats.Length; i++) if (mats[i] != null && mats[i].name == "M_LightWarm") { mats[i] = dimLight; ch = true; }
                if (ch) mr.sharedMaterials = mats;
            }
            var panelMat = GetOrMakeMat("M_C3PanelAccent", "#3E4A5C", 0f, "#000000", 0f);
            var trimMat = GetOrMakeMat("M_C3TrimDark", "#161C26", 0f, "#000000", 0f);
            AccentBox(root.transform, "Accent_Panel_3", new Vector3(4f, 3.3f, -11.72f), new Vector3(3.6f, 1.5f, 0.05f), panelMat);
            AccentBox(root.transform, "Accent_Trim_3", new Vector3(4f, 2.62f, -11.72f), new Vector3(5.4f, 0.22f, 0.07f), trimMat);
            WingAKit.SavePrefab(root, PrefabPath);
            AssetDatabase.SaveAssets();
            Debug.Log("[Chamber3Builder] built " + PrefabPath);
        }

        static Material GetOrMakeMat(string name, string hex, float _unused, string emHex, float emI)
        {
            string path = "Assets/Art/Materials/" + name + ".mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null)
            {
                m = new Material(AssetDatabase.LoadAssetAtPath<Material>("Assets/Art/Materials/M_Wall.mat").shader);
                AssetDatabase.CreateAsset(m, path);
            }
            ColorUtility.TryParseHtmlString(hex, out var c);
            m.SetColor("_BaseColor", c); m.SetFloat("_Smoothness", 0.35f); m.SetFloat("_Metallic", 0f);
            if (emI > 0f)
            {
                ColorUtility.TryParseHtmlString(emHex, out var e);
                m.EnableKeyword("_EMISSION"); m.SetColor("_EmissionColor", e.linear * emI);
                m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
            }
            EditorUtility.SetDirty(m);
            return m;
        }

        static void AccentBox(Transform root, string name, Vector3 pos, Vector3 size, Material mat)
        {
            var g = GameObject.CreatePrimitive(PrimitiveType.Cube);
            g.name = name; g.layer = LayerMask.NameToLayer("Environment");
            Object.DestroyImmediate(g.GetComponent<Collider>());
            g.transform.SetParent(root, false); g.transform.localPosition = pos; g.transform.localScale = size;
            var r = g.GetComponent<MeshRenderer>(); r.sharedMaterial = mat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }
    }
}
