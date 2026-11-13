using System.IO;
using UnityEditor;
using UnityEngine;
using Stateless.FX;
using Stateless.Player;
using Stateless.World;

namespace Stateless.EditorTools
{
    /// <summary>Builds Assets/Prefabs/Puzzle/*.prefab (PLAN 4.10, T20) from the puzzle FBX and the World components.</summary>
    public static class PuzzlePrefabBuilder
    {
        const string Fbx = "Assets/Art/Kit/Puzzle/";
        const string Out = "Assets/Prefabs/Puzzle/";
        const string Mats = "Assets/Art/Materials/";

        static int L(string n) => LayerMask.NameToLayer(n);
        static Color Hex(string h) { ColorUtility.TryParseHtmlString(h, out var c); return c; }

        [MenuItem("Stateless/Build/Puzzle Prefabs")]
        public static void BuildAll()
        {
            Directory.CreateDirectory(Out.TrimEnd('/'));
            Directory.CreateDirectory("Assets/Prefabs/Kit");
            PressurePlate(); CrateRail(); LiquidSocket(); Fuse(); FuseSocket(); Lever(); CeilingFan();
            Heater(); Cooler(); LiveWire(); Drain(); BlastDoor(); VentShutter(); IndicatorLamp(); Checkpoint();
            RailKit(); Cable();
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("[PuzzlePrefabBuilder] puzzle prefabs built");
        }

        // ---------- helpers ----------
        static GameObject Mesh(Transform parent, string childName, string fbx, string objName, int layer, bool useFbxLocal = true)
        {
            var src = AssetDatabase.LoadAssetAtPath<GameObject>(Fbx + fbx + ".fbx");
            if (src == null) throw new FileNotFoundException(fbx);
            MeshRenderer mr = null;
            foreach (var r in src.GetComponentsInChildren<MeshRenderer>(true))
                if (objName == null || r.name == objName) { mr = r; break; }
            if (mr == null) throw new FileNotFoundException(fbx + "/" + objName);
            var go = new GameObject(childName) { layer = layer };
            go.transform.SetParent(parent, false);
            if (useFbxLocal && mr.transform != src.transform) go.transform.localPosition = mr.transform.localPosition;
            go.AddComponent<MeshFilter>().sharedMesh = mr.GetComponent<MeshFilter>().sharedMesh;
            go.AddComponent<MeshRenderer>().sharedMaterials = mr.sharedMaterials;
            return go;
        }

        static Light AddLight(Transform parent, string hex, float intensity, float range, Vector3 localPos)
        {
            var go = new GameObject("AccentLight");
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            var l = go.AddComponent<Light>();
            l.type = LightType.Point; l.color = Hex(hex); l.intensity = intensity; l.range = range;
            l.shadows = LightShadows.None;
            return l;
        }

        static BoxCollider Box(GameObject go, Vector3 center, Vector3 size, bool trigger)
        {
            var b = go.AddComponent<BoxCollider>();
            b.center = center; b.size = size; b.isTrigger = trigger;
            return b;
        }

        /// <summary>Simple looping particle system using a project particle material.</summary>
        static ParticleSystem Particles(Transform parent, string name, string mat, Vector3 localPos, Vector3 boxSize,
            float rate, float lifetime, Vector3 velocity, float size, Color color, bool stretch = false)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.loop = true; main.playOnAwake = true;
            main.duration = 5f;
            main.startLifetime = lifetime;
            main.startSpeed = 0f;
            main.startSize = size;
            main.startColor = color;
            main.simulationSpace = ParticleSystemSimulationSpace.Local;
            main.maxParticles = 200;
            var em = ps.emission; em.rateOverTime = rate;
            var sh = ps.shape; sh.shapeType = ParticleSystemShapeType.Box; sh.scale = boxSize;
            var vel = ps.velocityOverLifetime; vel.enabled = true; vel.space = ParticleSystemSimulationSpace.Local;
            vel.x = velocity.x; vel.y = velocity.y; vel.z = velocity.z;
            var col = ps.colorOverLifetime; col.enabled = true;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                      new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.2f), new GradientAlphaKey(0f, 1f) });
            col.color = g;
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = AssetDatabase.LoadAssetAtPath<Material>(Mats + mat + ".mat");
            if (stretch) { r.renderMode = ParticleSystemRenderMode.Stretch; r.lengthScale = 4f; r.velocityScale = 0.05f; }
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            return ps;
        }

        static void Save(GameObject root, string name) => WingAKit.SavePrefab(root, Out + name + ".prefab");

        // ---------- prefabs ----------
        static void PressurePlate()
        {
            var root = new GameObject("PressurePlate") { layer = L("Trigger") };
            Box(root, new Vector3(0, 0.5f, 0), new Vector3(2.4f, 1f, 2.4f), true);
            Mesh(root.transform, "Base", "SM_Plate", "Base", L("Puzzle"));
            var pad = Mesh(root.transform, "Pad", "SM_Plate", "Pad", L("Puzzle"));
            var light = AddLight(root.transform, "#FF9B2F", 2f, 4f, new Vector3(0, 0.6f, 0));
            var plate = root.AddComponent<PressurePlate>();
            WingAKit.SetRef(plate, "pad", pad.transform);
            WingAKit.SetValue(plate, "padDepression", 0.09f);
            WingAKit.SetValue(plate, "latching", false);
            var lamp = root.AddComponent<SignalLamp>();
            WingAKit.SetRef(lamp, "source", plate);
            WingAKit.SetRefs(lamp, "renderers", pad.GetComponent<Renderer>());
            WingAKit.SetValue(lamp, "onEmission", Hex("#FF9B2F") * 2.5f);
            WingAKit.SetRef(lamp, "accentLight", light);
            Save(root, "PressurePlate");
        }

        static void CrateRail()
        {
            var root = new GameObject("Crate_Rail") { layer = L("Puzzle") };
            var rb = root.AddComponent<Rigidbody>();
            rb.mass = 100f; rb.linearDamping = 3.5f; rb.angularDamping = 2f;
            rb.interpolation = RigidbodyInterpolation.Interpolate;
            rb.constraints = RigidbodyConstraints.FreezeRotation;
            var bc = Box(root, Vector3.zero, Vector3.one * 1.95f, false);
            bc.sharedMaterial = AssetDatabase.LoadAssetAtPath<PhysicsMaterial>("Assets/Physics Materials/CrateFriction.physicMaterial");
            Mesh(root.transform, "Mesh", "SM_Crate", null, L("Puzzle"));
            root.AddComponent<PushableCrate>();
            root.AddComponent<CrateRail>();
            Save(root, "Crate_Rail");
        }

        static void LiquidSocket()
        {
            var root = new GameObject("LiquidSocket") { layer = L("Trigger") };
            Box(root, new Vector3(0, 0.3f, 0), new Vector3(1.8f, 0.6f, 1.8f), true);
            Mesh(root.transform, "Basin", "SM_SocketBasin", "Basin", L("Puzzle"));
            var fill = Mesh(root.transform, "Fill", "SM_SocketBasin", "Fill", L("Puzzle"));
            AddLight(root.transform, "#25C8F2", 1.5f, 3.5f, new Vector3(0, 0.5f, 0));
            var s = root.AddComponent<LiquidSocket>();
            WingAKit.SetValue(s, "latching", true);
            WingAKit.SetRef(s, "fillRenderer", fill.GetComponent<Renderer>());
            WingAKit.SetValue(s, "filledColor", Hex("#25C8F2"));
            Save(root, "LiquidSocket");
        }

        static void Fuse()
        {
            var root = new GameObject("Fuse") { layer = L("Puzzle") };
            var rb = root.AddComponent<Rigidbody>();
            rb.mass = 2f; rb.linearDamping = 1f;
            var cc = root.AddComponent<CapsuleCollider>();
            cc.direction = 1; cc.radius = 0.11f; cc.height = 0.45f;
            Mesh(root.transform, "Mesh", "SM_Fuse", null, L("Puzzle"));
            root.AddComponent<Carryable>();
            Save(root, "Fuse");
        }

        static void FuseSocket()
        {
            var root = new GameObject("FuseSocket") { layer = L("Trigger") };
            Box(root, new Vector3(0, 1, 0), new Vector3(2, 2, 1.5f), true);
            var box = Mesh(root.transform, "Box", "SM_FuseBox", null, L("Puzzle"), false);
            box.transform.localPosition = new Vector3(0, 0, -0.74f);
            var s = root.AddComponent<DoorSocket>();
            WingAKit.SetValue(s, "latching", true);
            WingAKit.SetValue(s, "seatOffset", new Vector3(0, 1.2f, -0.62f));
            Save(root, "FuseSocket");
        }

        static void Lever()
        {
            var root = new GameObject("Lever") { layer = L("Trigger") };
            Box(root, new Vector3(0, 1, 0), new Vector3(2, 2, 2), true);
            Mesh(root.transform, "Base", "SM_Lever", "Base", L("Puzzle"));
            var pivot = new GameObject("HandlePivot") { layer = L("Puzzle") };
            pivot.transform.SetParent(root.transform, false);
            pivot.transform.localPosition = new Vector3(0, 1, 0);
            var handle = Mesh(pivot.transform, "Handle", "SM_Lever", "Handle", L("Puzzle"), false);
            var s = root.AddComponent<ReleaseLever>();
            WingAKit.SetValue(s, "latching", true);
            WingAKit.SetRef(s, "handle", handle.transform);
            WingAKit.SetValue(s, "pulledEuler", new Vector3(55, 0, 0));
            Save(root, "Lever");
        }

        static void CeilingFan()
        {
            var root = new GameObject("CeilingFan") { layer = L("Trigger") };
            Box(root, new Vector3(0, -2f, 0), new Vector3(2.4f, 4f, 2.4f), true);
            Mesh(root.transform, "Housing", "SM_Fan", "Housing", L("Puzzle"));
            var blades = Mesh(root.transform, "Blades", "SM_Fan", "Blades", L("Puzzle"));
            Particles(root.transform, "Streaks", "M_Particle_Streak", new Vector3(0, -0.6f, 0), new Vector3(2.2f, 0.1f, 2.2f),
                40f, 0.4f, new Vector3(0, -9f, 0), 0.5f, new Color(1, 1, 1, 0.25f), true);
            var draft = root.AddComponent<DraftZone>();
            var spin = root.AddComponent<FanSpinner>();
            WingAKit.SetRef(spin, "blades", blades.transform);
            WingAKit.SetRef(spin, "zone", draft);
            Save(root, "CeilingFan");
        }

        static GameObject HazardBase(string name, string fbx, Vector3 trigCenter, Vector3 trigSize)
        {
            var root = new GameObject(name) { layer = L("Trigger") };
            Box(root, trigCenter, trigSize, true);
            Mesh(root.transform, "Mesh", fbx, null, L("Puzzle"));
            return root;
        }

        static void Heater()
        {
            var root = HazardBase("HeaterCoil", "SM_Heater", new Vector3(0, 0.6f, 0), new Vector3(2.15f, 1.2f, 2.4f));
            Particles(root.transform, "Haze", "M_Particle_Soft", new Vector3(0, 0.15f, 0), new Vector3(1.8f, 0.05f, 2f),
                10f, 1.2f, new Vector3(0, 0.67f, 0), 0.5f, new Color(1f, 0.55f, 0.2f, 0.15f));
            AddLight(root.transform, "#FF3B30", 2.5f, 4.5f, new Vector3(0, 0.5f, 0));
            var h = root.AddComponent<HazardZone>();
            WingAKit.SetValue(h, "convert", true);
            WingAKit.SetValue(h, "convertFrom", MatterState.Liquid);
            WingAKit.SetValue(h, "convertTo", MatterState.Gas);
            WingAKit.SetValue(h, "killSolid", true);
            WingAKit.SetValue(h, "deathMessage", "INCINERATED");
            Save(root, "HeaterCoil");
        }

        static void Cooler()
        {
            var root = HazardBase("CoolingGrate", "SM_Cooler", new Vector3(0, 1.5f, 0), new Vector3(3f, 3f, 3f));
            Particles(root.transform, "Mist", "M_Particle_Soft", new Vector3(0, 0.15f, 0), new Vector3(2.6f, 0.1f, 2.6f),
                8f, 1.5f, new Vector3(0, 0.1f, 0), 0.8f, new Color(0.7f, 0.9f, 1f, 0.2f));
            AddLight(root.transform, "#9FE8FF", 1.5f, 4f, new Vector3(0, 0.5f, 0));
            var h = root.AddComponent<HazardZone>();
            WingAKit.SetValue(h, "convert", true);
            WingAKit.SetValue(h, "convertFrom", MatterState.Gas);
            WingAKit.SetValue(h, "convertTo", MatterState.Liquid);
            Save(root, "CoolingGrate");
        }

        static void LiveWire()
        {
            var root = HazardBase("LiveWire", "SM_LiveWire", new Vector3(0, 0.5f, 0), new Vector3(3.5f, 1f, 1f));
            Particles(root.transform, "Sparks", "M_Particle_Spark", new Vector3(0, 0.35f, 0), new Vector3(3f, 0.05f, 0.1f),
                4f, 0.4f, new Vector3(0, 0.5f, 0), 0.08f, Hex("#FFE14A"));
            AddLight(root.transform, "#7FD0FF", 2f, 3.5f, new Vector3(0, 0.5f, 0.3f));
            var h = root.AddComponent<HazardZone>();
            WingAKit.SetValue(h, "convert", true);
            WingAKit.SetValue(h, "convertFrom", MatterState.Liquid);
            WingAKit.SetValue(h, "convertTo", MatterState.Gas);
            Save(root, "LiveWire");
        }

        static void Drain()
        {
            var root = HazardBase("FloorDrain", "SM_Drain", new Vector3(0, 0.3f, 0), new Vector3(1f, 0.6f, 1.25f));
            Particles(root.transform, "Swirl", "M_Particle_Soft", new Vector3(0, 0.08f, 0), new Vector3(0.6f, 0.02f, 0.8f),
                12f, 1f, new Vector3(0, 0f, 0), 0.08f, Hex("#25C8F2"));
            AddLight(root.transform, "#25C8F2", 1.2f, 2.5f, new Vector3(0, 0.3f, 0));
            var h = root.AddComponent<HazardZone>();
            WingAKit.SetValue(h, "killLiquid", true);
            WingAKit.SetValue(h, "deathMessage", "DOWN THE DRAIN");
            Save(root, "FloorDrain");
        }

        static void BlastDoor()
        {
            var root = new GameObject("BlastDoor") { layer = L("Puzzle") };
            Box(root, Vector3.zero, new Vector3(1.96f, 3f, 0.3f), false);
            Mesh(root.transform, "Mesh", "SM_BlastDoor", null, L("Puzzle"));
            var d = root.AddComponent<SlidingDoor>();
            WingAKit.SetValue(d, "slideDistance", -3.05f);
            WingAKit.SetValue(d, "openDuration", 1.1f);
            Save(root, "BlastDoor");
        }

        static void VentShutter()
        {
            var root = new GameObject("VentShutter") { layer = L("Puzzle") };
            Box(root, Vector3.zero, new Vector3(1.7f, 1.3f, 0.2f), false);
            Mesh(root.transform, "Mesh", "SM_VentShutter", null, L("Puzzle"));
            var d = root.AddComponent<SlidingDoor>();
            WingAKit.SetValue(d, "slideDistance", -1.3f);
            WingAKit.SetValue(d, "openDuration", 0.6f);
            Save(root, "VentShutter");
        }

        static void IndicatorLamp()
        {
            var root = new GameObject("IndicatorLamp");
            Mesh(root.transform, "Base", "SM_Lamp", "Base", 0);
            var dome = Mesh(root.transform, "Dome", "SM_Lamp", "Dome", 0);
            var light = AddLight(root.transform, "#4DFF9A", 2f, 3f, new Vector3(0, 0, 0.3f));
            var lamp = root.AddComponent<SignalLamp>();
            WingAKit.SetRefs(lamp, "renderers", dome.GetComponent<Renderer>());
            WingAKit.SetRef(lamp, "accentLight", light);
            Save(root, "IndicatorLamp");
        }

        static void Checkpoint()
        {
            var root = new GameObject("Checkpoint") { layer = L("Trigger") };
            Box(root, new Vector3(0, 1.5f, 0), new Vector3(4f, 3f, 1.5f), true);
            root.AddComponent<Stateless.World.Checkpoint>();
            Save(root, "Checkpoint");
        }

        static void SingleMeshKit(string name, string fbx, int layer)
        {
            var root = new GameObject(name) { layer = layer };
            var src = AssetDatabase.LoadAssetAtPath<GameObject>(Fbx + fbx + ".fbx");
            var mr = src.GetComponentInChildren<MeshRenderer>();
            root.AddComponent<MeshFilter>().sharedMesh = mr.GetComponent<MeshFilter>().sharedMesh;
            root.AddComponent<MeshRenderer>().sharedMaterials = mr.sharedMaterials;
            WingAKit.SavePrefab(root, "Assets/Prefabs/Kit/" + name + ".prefab");
        }

        static void RailKit() => SingleMeshKit("Rail_2m", "SM_Rail_2m", L("Environment"));

        /// <summary>Cable_1m segment used by WingAKit.Cable (saved under Kit so Place finds it first).</summary>
        static void Cable() => SingleMeshKit("Cable_1m", "SM_Cable_1m", 0);
    }
}
