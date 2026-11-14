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
            RailKit(); Cable(); DoorHeadLampsPrefab();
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


        /// <summary>Burst/stream system: sphere emitter, fade-out; rate 0 = only fired through Emit().</summary>
        static ParticleSystem Burst(Transform parent, string name, string mat, Vector3 localPos, float radius, float speed,
            float lifetime, float size, Color color, float gravity = 0f, float rate = 0f, bool world = false)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.loop = true; main.playOnAwake = true; main.duration = 5f;
            main.startLifetime = lifetime;
            main.startSpeed = speed;
            main.startSize = size;
            main.startColor = color;
            main.gravityModifier = gravity;
            main.simulationSpace = world ? ParticleSystemSimulationSpace.World : ParticleSystemSimulationSpace.Local;
            main.maxParticles = 200;
            var em = ps.emission; em.rateOverTime = rate;
            var sh = ps.shape; sh.shapeType = ParticleSystemShapeType.Sphere; sh.radius = radius;
            var col = ps.colorOverLifetime; col.enabled = true;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                      new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0.8f, 0.5f), new GradientAlphaKey(0f, 1f) });
            col.color = g;
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = AssetDatabase.LoadAssetAtPath<Material>(Mats + mat + ".mat");
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            return ps;
        }

        /// <summary>Single expanding ring on the floor (ripple / dust ring). Fired with Emit(1).</summary>
        static ParticleSystem Ring(Transform parent, string name, Vector3 localPos, float startDiameter, float endDiameter, float lifetime, Color color)
        {
            var ps = Burst(parent, name, "M_Particle_Ring", localPos, 0.01f, 0f, lifetime, endDiameter, color);
            var main = ps.main; main.startRotation = 0f;
            var sh = ps.shape; sh.enabled = false;
            var sz = ps.sizeOverLifetime; sz.enabled = true;
            sz.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, startDiameter / endDiameter), new Keyframe(1f, 1f)));
            ps.GetComponent<ParticleSystemRenderer>().renderMode = ParticleSystemRenderMode.HorizontalBillboard;
            return ps;
        }

        static PuzzleFeedback Feedback(GameObject root, PuzzleFeedback.Kind kind, ParticleSystem[] streams, ParticleSystem[] bursts,
            Light light, Renderer glow, string glowMat, Color glowColor)
        {
            var f = root.AddComponent<PuzzleFeedback>();
            WingAKit.SetValue(f, "kind", kind);
            if (streams != null) WingAKit.SetRefs(f, "streams", System.Array.ConvertAll(streams, x => (Object)x));
            if (bursts != null) WingAKit.SetRefs(f, "bursts", System.Array.ConvertAll(bursts, x => (Object)x));
            if (light != null) WingAKit.SetRef(f, "accentLight", light);
            if (glow != null) WingAKit.SetRef(f, "glowRenderer", glow);
            WingAKit.SetValue(f, "glowMaterial", glowMat ?? "");
            WingAKit.SetValue(f, "glowColor", glowColor);
            return f;
        }

        static Color MatEmission(string mat, Color fallback)
        {
            var m = AssetDatabase.LoadAssetAtPath<Material>(Mats + mat + ".mat");
            if (m == null) return fallback;
            var c = m.GetColor("_EmissionColor");
            return c.maxColorComponent > 0.01f ? c : fallback;
        }

        static void Save(GameObject root, string name) => WingAKit.SavePrefab(root, Out + name + ".prefab");

        // ---------- prefabs ----------
        static void PressurePlate()
        {
            var root = new GameObject("PressurePlate") { layer = L("Trigger") };
            Box(root, new Vector3(0, 0.5f, 0), new Vector3(2.4f, 1f, 2.4f), true);
            Mesh(root.transform, "Base", "SM_Plate", "Base", L("Puzzle"));
            var pad = Mesh(root.transform, "Pad", "SM_Plate", "Pad", L("Puzzle"));
            // C17: the pad is a mesh with no solid collider; a thin trigger on its top (child of the pad, so it sinks with it) lets the player's ground shadow land on it.
            var padBounds = pad.GetComponent<MeshFilter>().sharedMesh.bounds;
            var surf = new GameObject("ShadowSurface") { layer = L("Puzzle") };
            surf.transform.SetParent(pad.transform, false);
            Box(surf, new Vector3(padBounds.center.x, padBounds.max.y - 0.005f, padBounds.center.z), new Vector3(padBounds.size.x, 0.01f, padBounds.size.z), true);
            surf.AddComponent<Stateless.FX.ShadowSurface>();
            var light = AddLight(root.transform, "#FF9B2F", 2f, 4f, new Vector3(0, 0.6f, 0));
            var plate = root.AddComponent<PressurePlate>();
            WingAKit.SetRef(plate, "pad", pad.transform);
            WingAKit.SetValue(plate, "padDepression", 0.09f);
            WingAKit.SetValue(plate, "latching", false);
            var lamp = root.AddComponent<SignalLamp>();
            WingAKit.SetRef(lamp, "source", plate);
            WingAKit.SetRefs(lamp, "renderers", pad.GetComponent<Renderer>());
            WingAKit.SetValue(lamp, "onEmission", Hex("#FF9B2F") * 1.6f);
            WingAKit.SetRef(lamp, "accentLight", light);
            Feedback(root, PuzzleFeedback.Kind.Plate, null, null, null, null, null, Color.white);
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
            // E2: a crate between the camera and the player (Liquid parked behind the C5 crate) hid them completely; it ghosts only while it really covers the player.
            var crateFade = root.AddComponent<Stateless.Cameras.FadeWithEnvironment>();
            WingAKit.SetValue(crateFade, "fadedAlpha", 0.3f);
            WingAKit.SetValue(crateFade, "padding", 0.0f);
            var dust = Burst(root.transform, "Dust", "M_Particle_Soft", Vector3.zero, 0.4f, 0.3f, 0.7f, 0.5f, new Color(0.75f, 0.72f, 0.65f, 0.35f), -0.05f, 0f, true);
            Feedback(root, PuzzleFeedback.Kind.Crate, new[] { dust }, null, null, null, null, Color.white);
            Save(root, "Crate_Rail");
        }

        static void LiquidSocket()
        {
            var root = new GameObject("LiquidSocket") { layer = L("Trigger") };
            Box(root, new Vector3(0, 0.3f, 0), new Vector3(1.8f, 0.6f, 1.8f), true);
            Mesh(root.transform, "Basin", "SM_SocketBasin", "Basin", L("Puzzle"));
            var fill = Mesh(root.transform, "Fill", "SM_SocketBasin", "Fill", L("Puzzle"));
            var sockLight = AddLight(root.transform, "#25C8F2", 1.5f, 3.5f, new Vector3(0, 0.5f, 0));
            var ripple = Ring(root.transform, "Ripple", new Vector3(0, 0.12f, 0), 0.3f, 1.6f, 0.4f, Hex("#25C8F2"));
            var drops = Burst(root.transform, "Droplets", "M_Particle_Soft", new Vector3(0, 0.15f, 0), 0.5f, 2.6f, 0.7f, 0.09f, Hex("#25C8F2"), 1.2f);
            var s = root.AddComponent<LiquidSocket>();
            WingAKit.SetValue(s, "latching", true);
            WingAKit.SetRef(s, "fillRenderer", fill.GetComponent<Renderer>());
            WingAKit.SetValue(s, "filledColor", Hex("#25C8F2"));
            Feedback(root, PuzzleFeedback.Kind.LiquidSocket, null, new[] { drops, ripple }, sockLight, fill.GetComponent<Renderer>(), "", Hex("#25C8F2"));
            Save(root, "LiquidSocket");
        }

        static void Fuse()
        {
            var root = new GameObject("Fuse") { layer = L("Puzzle") };
            var rb = root.AddComponent<Rigidbody>();
            rb.mass = 2f; rb.linearDamping = 1f;
            var cc = root.AddComponent<CapsuleCollider>();
            cc.direction = 1; cc.radius = 0.11f; cc.height = 0.45f;
            var fm = Mesh(root.transform, "Mesh", "SM_Fuse", null, L("Puzzle"));
            root.AddComponent<Carryable>();
            Feedback(root, PuzzleFeedback.Kind.Fuse, null, null, null, fm.GetComponent<Renderer>(), "M_AccentSolid", Hex("#FF9B2F") * 1.4f);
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
            var fsp = Burst(root.transform, "Sparks", "M_Particle_Spark", new Vector3(0, 1.2f, -0.5f), 0.1f, 3.2f, 0.45f, 0.09f, Hex("#FFE14A"), 1.5f);
            Feedback(root, PuzzleFeedback.Kind.FuseSocket, null, new[] { fsp }, null, box.GetComponent<Renderer>(), "M_AccentSolid", Hex("#FF9B2F"));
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
            var lvLight = AddLight(root.transform, "#B68CFF", 2f, 3f, new Vector3(0, 1.4f, 0.4f));
            // E3: the knob uses its own saturated-violet material (the shared M_AccentGas base is pale lilac and read white under light + bloom).
            var knobMat = AssetDatabase.LoadAssetAtPath<Material>(Mats + "M_LeverKnob.mat");
            if (knobMat == null)
            {
                knobMat = new Material(AssetDatabase.LoadAssetAtPath<Material>(Mats + "M_AccentGas.mat"));
                AssetDatabase.CreateAsset(knobMat, Mats + "M_LeverKnob.mat");
            }
            knobMat.SetColor("_BaseColor", Hex("#5A2BD8")); knobMat.SetFloat("_Smoothness", 0.25f);
            EditorUtility.SetDirty(knobMat);
            var hr = handle.GetComponent<Renderer>(); var hm = hr.sharedMaterials;
            for (int i = 0; i < hm.Length; i++) if (hm[i] != null && hm[i].name == "M_AccentGas") hm[i] = knobMat;
            hr.sharedMaterials = hm;
            Feedback(root, PuzzleFeedback.Kind.Lever, null, null, lvLight, hr, "M_LeverKnob", Hex("#4A18D0")); // E3: saturated violet (was pale #B68CFF x3 = white-hot knob under bloom)
            Save(root, "Lever");
        }

        static void CeilingFan()
        {
            var root = new GameObject("CeilingFan") { layer = L("Trigger") };
            Box(root, new Vector3(0, -2f, 0), new Vector3(2.4f, 4f, 2.4f), true);
            var housing = Mesh(root.transform, "Housing", "SM_Fan", "Housing", L("Puzzle"));
            var blades = Mesh(root.transform, "Blades", "SM_Fan", "Blades", L("Puzzle"));
            // T37 P3: thin violet additive streaks (T_Streak), stretched along the downward flow, ~30/s.
            var streaks = Particles(root.transform, "Streaks", "M_Particle_Streak", new Vector3(0, -0.6f, 0), new Vector3(2.2f, 0.1f, 2.2f),
                30f, 0.4f, new Vector3(0, -9f, 0), 0.05f, Hex("#B07CFF"), true);
            var floorDust = Burst(root.transform, "FloorDust", "M_Particle_Soft", new Vector3(0, -3.95f, 0), 0.9f, 1.4f, 0.8f, 0.55f, new Color(0.85f, 0.9f, 1f, 0.18f), 0f, 14f);
            var fsh = floorDust.shape; fsh.shapeType = ParticleSystemShapeType.Circle; fsh.radius = 0.9f; fsh.radiusThickness = 0f;
            var draft = root.AddComponent<DraftZone>();
            var spin = root.AddComponent<FanSpinner>();
            WingAKit.SetRef(spin, "blades", blades.transform);
            WingAKit.SetRef(spin, "zone", draft);
            // T37 P3: the housing accent band glows (x1.5 of the Gas accent) while running and goes dark when stopped.
            Feedback(root, PuzzleFeedback.Kind.Fan, new[] { streaks, floorDust }, null, null, housing.GetComponent<Renderer>(), "M_AccentGas",
                Hex("#B68CFF").linear * 1.5f);
            // T37 P2: fades out of the camera's way like the environment (housing + blades are Puzzle layer).
            var fanFade = root.AddComponent<Stateless.Cameras.FadeWithEnvironment>();
            // E1: the fan hangs between the camera and the player most of the time; hiding it (like doors and lamps) also hid its on/off cue.
            WingAKit.SetValue(fanFade, "fadedAlpha", 0.12f);
            WingAKit.SetValue(fanFade, "fadedEmission", 0.6f);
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
            var haze = Particles(root.transform, "Haze", "M_Particle_Soft", new Vector3(0, 0.15f, 0), new Vector3(1.8f, 0.05f, 2f),
                10f, 1.2f, new Vector3(0, 0.67f, 0), 0.5f, new Color(1f, 0.55f, 0.2f, 0.15f));
            var hLight = AddLight(root.transform, "#FF3B30", 2.5f, 4.5f, new Vector3(0, 0.5f, 0));
            var h = root.AddComponent<HazardZone>();
            WingAKit.SetValue(h, "convert", true);
            WingAKit.SetValue(h, "convertFrom", MatterState.Liquid);
            WingAKit.SetValue(h, "convertTo", MatterState.Gas);
            WingAKit.SetValue(h, "killSolid", true);
            WingAKit.SetValue(h, "deathMessage", "INCINERATED");
            Feedback(root, PuzzleFeedback.Kind.Heater, new[] { haze }, null, hLight, root.transform.Find("Mesh").GetComponent<Renderer>(), "M_Heater",
                MatEmission("M_Heater", new Color(3f, 0.13f, 0.09f)));
            Save(root, "HeaterCoil");
        }

        static void Cooler()
        {
            var root = HazardBase("CoolingGrate", "SM_Cooler", new Vector3(0, 1.5f, 0), new Vector3(3f, 3f, 3f));
            Particles(root.transform, "Mist", "M_Particle_Soft", new Vector3(0, 0.15f, 0), new Vector3(2.6f, 0.1f, 2.6f),
                8f, 1.5f, new Vector3(0, 0.1f, 0), 0.8f, new Color(0.7f, 0.9f, 1f, 0.2f));
            var cLight = AddLight(root.transform, "#9FE8FF", 1.5f, 4f, new Vector3(0, 0.5f, 0));
            var frost = Burst(root.transform, "Frost", "M_Particle_Soft", new Vector3(0, 0.8f, 0), 1.0f, 1.2f, 0.9f, 0.14f, new Color(0.8f, 0.95f, 1f, 0.9f), 0.25f);
            var h = root.AddComponent<HazardZone>();
            WingAKit.SetValue(h, "convert", true);
            WingAKit.SetValue(h, "convertFrom", MatterState.Gas);
            WingAKit.SetValue(h, "convertTo", MatterState.Liquid);
            Feedback(root, PuzzleFeedback.Kind.Cooler, null, new[] { frost }, cLight, null, null, Color.white);
            Save(root, "CoolingGrate");
        }

        static void LiveWire()
        {
            var root = HazardBase("LiveWire", "SM_LiveWire", new Vector3(0, 0.5f, 0), new Vector3(3.5f, 1f, 1f));
            Particles(root.transform, "Sparks", "M_Particle_Spark", new Vector3(0, 0.35f, 0), new Vector3(3f, 0.05f, 0.1f),
                4f, 0.4f, new Vector3(0, 0.5f, 0), 0.08f, Hex("#FFE14A"));
            var wLight = AddLight(root.transform, "#7FD0FF", 2f, 3.5f, new Vector3(0, 0.5f, 0.3f));
            var arcs = Burst(root.transform, "Arcs", "M_Particle_Spark", new Vector3(0, 0.4f, 0), 0.4f, 4.5f, 0.5f, 0.1f, Hex("#FFE14A"), 1.8f);
            var h = root.AddComponent<HazardZone>();
            WingAKit.SetValue(h, "convert", true);
            WingAKit.SetValue(h, "convertFrom", MatterState.Liquid);
            WingAKit.SetValue(h, "convertTo", MatterState.Gas);
            Feedback(root, PuzzleFeedback.Kind.LiveWire, null, new[] { arcs }, wLight, root.transform.Find("Mesh").GetComponent<Renderer>(), "M_Electric",
                MatEmission("M_Electric", new Color(4f, 3f, 0.27f)));
            Save(root, "LiveWire");
        }

        static void Drain()
        {
            var root = HazardBase("FloorDrain", "SM_Drain", new Vector3(0, 0.3f, 0), new Vector3(1f, 0.6f, 1.25f));
            var swirl = Particles(root.transform, "Swirl", "M_Particle_Soft", new Vector3(0, 0.08f, 0), new Vector3(0.6f, 0.02f, 0.8f),
                12f, 1f, new Vector3(0, 0f, 0), 0.12f, Hex("#25C8F2"));
            // 12 particles orbiting inward at 1 rev/s.
            var ssh = swirl.shape; ssh.shapeType = ParticleSystemShapeType.Circle; ssh.radius = 0.42f; ssh.radiusThickness = 0f;
            var svel = swirl.velocityOverLifetime; svel.enabled = true; svel.x = 0f; svel.y = 0f; svel.z = 0f;
            svel.orbitalY = 2f * Mathf.PI; svel.radial = -0.4f;
            var dLight = AddLight(root.transform, "#25C8F2", 1.2f, 2.5f, new Vector3(0, 0.3f, 0));
            var dPull = Burst(root.transform, "Pull", "M_Particle_Soft", new Vector3(0, 0.5f, 0), 0.4f, 1.0f, 0.6f, 0.1f, Hex("#25C8F2"), 2.5f);
            var h = root.AddComponent<HazardZone>();
            WingAKit.SetValue(h, "killLiquid", true);
            WingAKit.SetValue(h, "deathMessage", "DOWN THE DRAIN");
            Feedback(root, PuzzleFeedback.Kind.Drain, null, new[] { dPull }, dLight, null, null, Color.white);
            Save(root, "FloorDrain");
        }

        static void BlastDoor()
        {
            var root = new GameObject("BlastDoor") { layer = L("Puzzle") };
            Box(root, Vector3.zero, new Vector3(1.96f, 3f, 0.3f), false);
            var mesh = Mesh(root.transform, "Mesh", "SM_BlastDoor", null, L("Puzzle"));
            // T37 P5: chevrons use the yellow/black hazard material, never the Solid orange accent.
            var hazardDoor = AssetDatabase.LoadAssetAtPath<Material>(Mats + "M_HazardDoor.mat");
            var mr = mesh.GetComponent<MeshRenderer>();
            var mats = mr.sharedMaterials;
            for (int i = 0; i < mats.Length; i++) if (mats[i] != null && mats[i].name == "M_Hazard" && hazardDoor != null) mats[i] = hazardDoor;
            mr.sharedMaterials = mats;
            root.AddComponent<Stateless.Cameras.FadeWithEnvironment>(); // T37 P1
            var d = root.AddComponent<SlidingDoor>();
            WingAKit.SetValue(d, "slideDistance", -3.05f);
            WingAKit.SetValue(d, "openDuration", 1.1f);
            Feedback(root, PuzzleFeedback.Kind.Door, null, null, null, null, null, Color.white);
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
            Feedback(root, PuzzleFeedback.Kind.Door, null, null, null, null, null, Color.white);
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
            WingAKit.SetValue(lamp, "onEmission", Hex("#4DFF9A") * 1.6f);
            root.AddComponent<Stateless.Cameras.FadeWithEnvironment>(); // E1: the previous chamber's exit lamp glowed over the player at spawn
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

        /// <summary>Three small emissive discs on the +Z face of the door wall head (x -1/0/1, y 3.4), lit by DoorHeadLamps.</summary>
        static void DoorHeadLampsPrefab()
        {
            var root = new GameObject("DoorHeadLamps");
            var cyl = Resources.GetBuiltinResource<Mesh>("Cylinder.fbx");
            var mat = AssetDatabase.LoadAssetAtPath<Material>(Mats + "M_SignalOff.mat");
            var dots = new Renderer[3];
            for (int i = 0; i < 3; i++)
            {
                var d = new GameObject("Dot" + i);
                d.transform.SetParent(root.transform, false);
                // Wall-baked housing spans z 0.23..0.31; the disc sits 1 cm proud of it.
                d.transform.localPosition = new Vector3(1f - i, 3.4f, 0.32f);
                d.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
                d.transform.localScale = new Vector3(0.144f, 0.01f, 0.144f); // T37 P1: ~40 % smaller
                d.AddComponent<MeshFilter>().sharedMesh = cyl;
                var mr = d.AddComponent<MeshRenderer>();
                mr.sharedMaterial = mat;
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                dots[i] = mr;
            }
            var lamps = root.AddComponent<Stateless.FX.DoorHeadLamps>();
            WingAKit.SetRefs(lamps, "dots", dots);
            root.AddComponent<Stateless.Cameras.FadeWithEnvironment>(); // T37 P1
            Save(root, "DoorHeadLamps");
        }

        static void RailKit() => SingleMeshKit("Rail_2m", "SM_Rail_2m", L("Environment"));

        /// <summary>Cable_1m segment used by WingAKit.Cable (saved under Kit so Place finds it first).</summary>
        static void Cable() => SingleMeshKit("Cable_1m", "SM_Cable_1m", 0);
    }
}
