using System;
using System.IO;
using UnityEditor;
using UnityEngine;
using Stateless.World;
using Object = UnityEngine.Object;

namespace Stateless.EditorTools
{
    /// <summary>Shared builder helpers for Wing A chambers (PLAN 4.9).</summary>
    public static class WingAKit
    {
        const string KitDir = "Assets/Prefabs/Kit/";
        const string PuzzleDir = "Assets/Prefabs/Puzzle/";

        static GameObject Load(string prefabName)
        {
            var go = AssetDatabase.LoadAssetAtPath<GameObject>(KitDir + prefabName + ".prefab");
            if (go == null) go = AssetDatabase.LoadAssetAtPath<GameObject>(PuzzleDir + prefabName + ".prefab");
            return go;
        }

        public static GameObject Place(string prefabName, Transform parent, Vector3 localPos, float yaw = 0f, string name = null)
        {
            var prefab = Load(prefabName);
            if (prefab == null) throw new FileNotFoundException("WingAKit.Place: prefab not found: " + prefabName);
            var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
            go.transform.localPosition = localPos;
            go.transform.localRotation = Quaternion.Euler(0f, yaw, 0f);
            if (!string.IsNullOrEmpty(name)) go.name = name;
            return go;
        }

        public static T Place<T>(string prefabName, Transform parent, Vector3 localPos, float yaw = 0f, string name = null) where T : Component
        {
            var go = Place(prefabName, parent, localPos, yaw, name);
            var c = go.GetComponent<T>();
            if (c == null) c = go.GetComponentInChildren<T>();
            if (c == null) throw new InvalidOperationException($"WingAKit.Place<{typeof(T).Name}>: {prefabName} has no such component");
            return c;
        }

        public static void SetRef(Object target, string field, Object value)
        {
            var so = new SerializedObject(target);
            var p = so.FindProperty(field);
            if (p == null) throw new ArgumentException($"{target.GetType().Name} has no serialized field '{field}'");
            p.objectReferenceValue = value;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        public static void SetRefs(Object target, string arrayField, params Object[] values)
        {
            var so = new SerializedObject(target);
            var p = so.FindProperty(arrayField);
            if (p == null) throw new ArgumentException($"{target.GetType().Name} has no serialized field '{arrayField}'");
            p.arraySize = values.Length;
            for (int i = 0; i < values.Length; i++) p.GetArrayElementAtIndex(i).objectReferenceValue = values[i];
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        public static void SetValue(Object target, string field, object value)
        {
            var so = new SerializedObject(target);
            var p = so.FindProperty(field);
            if (p == null) throw new ArgumentException($"{target.GetType().Name} has no serialized field '{field}'");
            switch (value)
            {
                case bool b: p.boolValue = b; break;
                case int i when p.propertyType == SerializedPropertyType.Enum: p.enumValueIndex = i; break;
                case int i: p.intValue = i; break;
                case float f: p.floatValue = f; break;
                case string s: p.stringValue = s; break;
                case Vector2 v2: p.vector2Value = v2; break;
                case Vector3 v3: p.vector3Value = v3; break;
                case Color c: p.colorValue = c; break;
                case Enum e: p.enumValueIndex = Array.IndexOf(Enum.GetValues(e.GetType()), e); break;
                default: throw new ArgumentException("Unsupported value type " + value.GetType());
            }
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        /// <summary>Signs have no kit prefab: instance the FBX directly (pivot = back plate, face toward +Z = south).</summary>
        public static GameObject PlaceSign(Transform parent, string fbx, string name, Vector3 localPos)
        {
            var src = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Art/Kit/Props/" + fbx + ".fbx");
            if (src == null) throw new FileNotFoundException("WingAKit.PlaceSign: " + fbx);
            var go = (GameObject)PrefabUtility.InstantiatePrefab(src, parent);
            go.name = name;
            go.transform.localPosition = localPos;
            go.transform.localRotation = Quaternion.identity;
            // E1: signs sit on dividers; a sign in front of the player (e.g. the "2" sign hiding the Liquid blob at its slot) ghosts out.
            var fade = go.AddComponent<Stateless.Cameras.FadeWithEnvironment>();
            SetValue(fade, "fadedAlpha", 0.12f);
            SetValue(fade, "padding", 0.2f);
            return go;
        }

        public static GameObject Trigger(string name, Transform parent, Vector3 localCenter, Vector3 size)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localCenter;
            go.layer = LayerMask.NameToLayer("Trigger");
            var bc = go.AddComponent<BoxCollider>();
            bc.isTrigger = true;
            bc.size = size;
            return go;
        }

        /// <summary>Floor tiles, floor/ceiling colliders, side walls, north wall with door frame, pillars, checkpoint.
        /// South-corner pillars are only placed with includeSouthWall (otherwise the previous chamber's north pillars occupy them).</summary>
        public static GameObject Shell(Transform root, float depth, bool includeSouthWall)
        {
            var shell = new GameObject("Shell");
            shell.transform.SetParent(root, false);
            int envLayer = LayerMask.NameToLayer("Environment");

            // Floor tiles (visual only), checker A/B.
            var floor = new GameObject("Floor").transform;
            floor.SetParent(shell.transform, false);
            int rows = Mathf.RoundToInt(depth / 2f);
            for (int ix = 0; ix < 6; ix++)
                for (int iz = 0; iz < rows; iz++)
                {
                    string n = ((ix + iz) % 2 == 0) ? "Floor_Tile_A" : "Floor_Tile_B";
                    Place(n, floor, new Vector3(-5f + 2f * ix, 0f, -1f - 2f * iz), 0f, $"Tile_{ix}_{iz}");
                }

            var fc = new GameObject("Floor_Collider") { layer = envLayer };
            fc.transform.SetParent(shell.transform, false);
            fc.transform.localPosition = new Vector3(0f, -0.25f, -depth / 2f);
            fc.AddComponent<BoxCollider>().size = new Vector3(12f, 0.5f, depth);

            var cc = new GameObject("Ceiling_Collider") { layer = envLayer };
            cc.transform.SetParent(shell.transform, false);
            cc.transform.localPosition = new Vector3(0f, 4.25f, -depth / 2f);
            cc.AddComponent<BoxCollider>().size = new Vector3(12.5f, 0.5f, depth);

            // Side walls: Wall_4m segments then a Wall_2m remainder. Yaw points the wall's +Z face inward.
            int fours = Mathf.FloorToInt(depth / 4f);
            bool two = Mathf.Abs(depth - fours * 4f - 2f) < 0.01f;
            foreach (int side in new[] { 1, -1 })
            {
                float x = 6f * side, yaw = side > 0 ? -90f : 90f;
                var walls = new GameObject(side > 0 ? "Walls_East" : "Walls_West").transform;
                walls.SetParent(shell.transform, false);
                for (int i = 0; i < fours; i++)
                    Place("Wall_4m", walls, new Vector3(x, 0f, -2f - 4f * i), yaw, $"Wall_4m_{i}");
                if (two) Place("Wall_2m", walls, new Vector3(x, 0f, -fours * 4f - 1f), yaw, "Wall_2m_End");
            }

            // North wall.
            var north = new GameObject("Wall_North").transform;
            north.SetParent(shell.transform, false);
            Place("Wall_4m", north, new Vector3(4f, 0f, -depth), 0f, "Wall_4m_E");
            Place("Wall_Door_4m", north, new Vector3(0f, 0f, -depth), 0f, "Wall_Door_4m");
            Place("Wall_4m", north, new Vector3(-4f, 0f, -depth), 0f, "Wall_4m_W");

            if (includeSouthWall)
            {
                var south = new GameObject("Wall_South").transform;
                south.SetParent(shell.transform, false);
                Place("Wall_4m", south, new Vector3(4f, 0f, 0f), 0f, "Wall_4m_E");
                Place("Wall_4m", south, new Vector3(0f, 0f, 0f), 0f, "Wall_4m_C");
                Place("Wall_4m", south, new Vector3(-4f, 0f, 0f), 0f, "Wall_4m_W");
            }

            // Pillars at the corners.
            var pillars = new GameObject("Pillars").transform;
            pillars.SetParent(shell.transform, false);
            foreach (int sx in new[] { 1, -1 })
            {
                Place("Pillar", pillars, new Vector3(6f * sx, 0f, -depth), 0f, sx > 0 ? "Pillar_NE" : "Pillar_NW");
                if (includeSouthWall) Place("Pillar", pillars, new Vector3(6f * sx, 0f, 0f), 0f, sx > 0 ? "Pillar_SE" : "Pillar_SW");
            }

            // Checkpoint trigger; chamber builders set chamberIndex.
            Trigger("Checkpoint", root, new Vector3(0f, 1.5f, -1.25f), new Vector3(4f, 3f, 1.5f)).AddComponent<Stateless.World.Checkpoint>();
            return shell;
        }

        /// <summary>BlastDoor prefab (T20) placed in the north door frame. Returns null with a warning until the prefab exists.</summary>
        public static SlidingDoor ExitDoor(Transform root, float depth)
        {
            if (Load("BlastDoor") == null)
            {
                Debug.LogWarning("[WingAKit] BlastDoor prefab not found yet (T20); ExitDoor skipped.");
                return null;
            }
            var d = Place<SlidingDoor>("BlastDoor", root, new Vector3(0f, 1.5f, -depth), 0f, "ExitDoor");
            SetValue(d, "slideDistance", -3.05f);
            // T30: the three door-head lamp dots on the wall above the door (lit by the gate that drives the door).
            if (Load("DoorHeadLamps") != null)
            {
                var head = Place<Stateless.FX.DoorHeadLamps>("DoorHeadLamps", root, new Vector3(0f, 0f, -depth), 0f, "DoorHeadLamps");
                SetRef(head, "door", d);
            }
            return d;
        }

        static Color SourceColor(SignalSource src)
        {
            string hex = src is LiquidSocket ? "#25C8F2" : src is ReleaseLever ? "#B68CFF" : "#FF9B2F";
            ColorUtility.TryParseHtmlString(hex, out var c);
            return c;
        }

        public static SignalGate Gate(Transform root, string name, SignalGate.Mode mode, SignalSource[] sources, params MonoBehaviour[] consumers)
        {
            var go = new GameObject(name);
            go.transform.SetParent(root, false);
            var g = go.AddComponent<SignalGate>();
            SetRefs(g, "sources", sources);
            SetValue(g, "mode", mode);
            SetRefs(g, "consumers", consumers);

            // T30: if this gate drives the exit door, hand its inputs (with source colours) to the door-head lamps.
            var headT = root.Find("DoorHeadLamps");
            var head = headT != null ? headT.GetComponent<Stateless.FX.DoorHeadLamps>() : null;
            if (head != null && Array.IndexOf(consumers, head.Door) >= 0)
            {
                SetRefs(head, "inputs", Array.ConvertAll(sources, x => (Object)x));
                var so = new SerializedObject(head);
                var arr = so.FindProperty("inputColors");
                arr.arraySize = sources.Length;
                for (int i = 0; i < sources.Length; i++) arr.GetArrayElementAtIndex(i).colorValue = SourceColor(sources[i]);
                so.ApplyModifiedPropertiesWithoutUndo();
            }
            return g;
        }

        /// <summary>CableStrip along an axis-aligned XZ polyline using Cable_1m segments (T12 asset). Adds SignalLamp (T18) when it exists.</summary>
        public static GameObject Cable(Transform root, string name, SignalSource source, params Vector2[] xzPoints)
        {
            var go = new GameObject(name);
            go.transform.SetParent(root, false);
            var seg = Load("Cable_1m");
            if (seg == null) Debug.LogWarning("[WingAKit] Cable_1m prefab not found; CableStrip '" + name + "' is empty.");
            for (int i = 0; seg != null && i < xzPoints.Length - 1; i++)
            {
                Vector2 a = xzPoints[i], b = xzPoints[i + 1];
                Vector2 d = b - a;
                float len = d.magnitude;
                if (len < 0.001f) continue;
                Vector2 dir = d / len;
                // Cable_1m runs +X; Unity yaw maps +X to (cos, -sin) in XZ.
                float yaw = -Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg;
                int n = Mathf.CeilToInt(len - 0.001f);
                for (int k = 0; k < n; k++)
                {
                    Vector2 p = a + dir * k;
                    var s = (GameObject)PrefabUtility.InstantiatePrefab(seg, go.transform);
                    s.transform.localPosition = new Vector3(p.x, 0.002f, p.y);
                    s.transform.localRotation = Quaternion.Euler(0f, yaw, 0f);
                    s.name = $"Cable_1m_{i}_{k}";
                }
            }
            var lampType = Type.GetType("Stateless.World.SignalLamp, Stateless.Runtime");
            if (lampType != null)
            {
                var lamp = go.AddComponent(lampType);
                SetRef(lamp, "source", source);
                if (ColorUtility.TryParseHtmlString("#4DFF9A", out var green)) SetValue(lamp, "onEmission", green * 1.3f);
                SetRefs(lamp, "renderers", Array.ConvertAll(go.GetComponentsInChildren<Renderer>(), r => (Object)r));
            }
            return go;
        }

        public static void SavePrefab(GameObject root, string path)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            PrefabUtility.SaveAsPrefabAsset(root, path);
            Object.DestroyImmediate(root);
        }
    }
}
