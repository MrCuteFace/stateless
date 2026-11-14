using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using Stateless.Player;
using Stateless.World;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace Stateless.Tests
{
    /// <summary>Per-camera "follow the player" hook; Capture calls it before every cell.</summary>
    public sealed class FrameStripFollow : MonoBehaviour
    {
        public Action Follow;
    }

    /// <summary>The Wing_A stage every strip runs on (CHARACTER_PLAN 7.1).</summary>
    public sealed class StripStage
    {
        public GameObject Player;
        public PlayerMotor Motor;
        public PlayerStateMachine SM;
        public PlayerCarry Carry;
        public ChamberManager Mgr;
        public Transform Chamber;   // chamber 1 instance
    }

    /// <summary>Summary of the last Capture (CHARACTER_PLAN 7.1).</summary>
    public sealed class StripResult
    {
        public string Path;
        public int Frames, Columns, Rows, CellW, CellH;
        public readonly List<float> Change = new List<float>();   // per cell: fraction of pixels that differ clearly from cell 0

        /// <summary>First cell that differs from cell 0 by more than <paramref name="threshold"/> of its pixels, or -1.</summary>
        public int FirstChangedCell(float threshold = 0.004f)
        {
            for (int i = 1; i < Change.Count; i++) if (Change[i] > threshold) return i;
            return -1;
        }
    }

    /// <summary>
    /// Frame-strip tool (CHARACTER_PLAN 7.1): renders N cells a fixed number of rendered frames apart (Time.captureDeltaTime = 1/60,
    /// so the spacing is exact) and tiles them into one PNG under Screenshots/Character/&lt;ticket&gt;/&lt;name&gt;.png.
    /// Each cell has a row of 6 x 6 px white squares in its bottom-left corner, one per cell index + 1.
    /// Extra (optional, trailing) parameters of Capture: preRollFrames (frames advanced under captureDeltaTime before cell 0) and
    /// onFrame (called at the end of every frame from cell 0 on, argument = frames since cell 0). onCell(i) fires at the end of the
    /// frame in which cell i was rendered, so a switch made in onCell(0) first shows in the frame after cell 0.
    /// </summary>
    public static class FrameStrip
    {
        public const string Root = "Screenshots/Character";
        public static StripResult Last;
        private static readonly Color32 ClearColor = new Color32(0x0C, 0x10, 0x16, 255);

        // ------------------------------------------------------------------ core

        public static IEnumerator Capture(string ticket, string name, Camera cam, int frames, int everyNthFrame,
                                          int cellW = 480, int cellH = 360, int columns = 0,
                                          Transform cropAround = null, Action<int> onCell = null,
                                          int preRollFrames = 0, Action<int> onFrame = null)
        {
            if (columns <= 0) columns = frames;
            int rows = (frames + columns - 1) / columns;
            bool crop = cropAround != null;
            int rtW = crop ? 1920 : cellW, rtH = crop ? 1080 : cellH;
            var rt = new RenderTexture(rtW, rtH, 24, RenderTextureFormat.ARGB32) { antiAliasing = 1 };
            var strip = new Texture2D(columns * cellW, rows * cellH, TextureFormat.RGB24, false);
            var cell = new Texture2D(cellW, cellH, TextureFormat.RGB24, false);
            var result = new StripResult { Frames = frames, Columns = columns, Rows = rows, CellW = cellW, CellH = cellH };
            Color32[] first = null;
            int shot = 0;
            Time.captureDeltaTime = 1f / 60f;
            try
            {
                for (int i = 0; i < preRollFrames; i++) yield return null;
                for (int f = 0; shot < frames; f++)
                {
                    if (f > 0) yield return null;
                    yield return new WaitForEndOfFrame();
                    if (f % everyNthFrame == 0)
                    {
                        cam.GetComponent<FrameStripFollow>()?.Follow?.Invoke();
                        cam.targetTexture = rt;
                        cam.Render();
                        cam.targetTexture = null;
                        RenderTexture.active = rt;
                        Rect window = new Rect(0, 0, cellW, cellH);
                        if (crop)
                        {
                            Vector3 sp = RenderWorldToScreen(cam, cropAround.position, rt);
                            float x0 = Mathf.Clamp(Mathf.Round(sp.x - cellW * 0.5f), 0, rtW - cellW);
                            float y0 = Mathf.Clamp(Mathf.Round(sp.y - cellH * 0.5f), 0, rtH - cellH);
                            window = new Rect(x0, y0, cellW, cellH);
                        }
                        cell.ReadPixels(window, 0, 0);
                        RenderTexture.active = null;
                        DrawMarkers(cell, shot + 1);
                        var px = cell.GetPixels32();
                        if (first == null) first = px;
                        result.Change.Add(Difference(first, px));
                        int col = shot % columns, row = shot / columns;
                        strip.SetPixels32(col * cellW, (rows - 1 - row) * cellH, cellW, cellH, px);
                        shot++;
                        onCell?.Invoke(shot - 1);
                    }
                    onFrame?.Invoke(f);
                }
            }
            finally
            {
                Time.captureDeltaTime = 0f;
                RenderTexture.active = null;
                if (cam != null) cam.targetTexture = null;
            }

            string dir = Path.Combine(ProjectRoot(), Root, ticket);
            Directory.CreateDirectory(dir);
            result.Path = Path.Combine(dir, name + ".png");
            strip.Apply();
            File.WriteAllBytes(result.Path, strip.EncodeToPNG());
            UnityEngine.Object.Destroy(rt);
            UnityEngine.Object.Destroy(strip);
            UnityEngine.Object.Destroy(cell);
            Last = result;
        }

        private static string ProjectRoot() { return Directory.GetParent(Application.dataPath).FullName; }

        private static Vector3 RenderWorldToScreen(Camera cam, Vector3 world, RenderTexture rt)
        {
            // Camera.WorldToScreenPoint is relative to the camera's pixel rect, which follows its targetTexture while set.
            Vector3 v = cam.WorldToViewportPoint(world);
            return new Vector3(v.x * rt.width, v.y * rt.height, v.z);
        }

        private static void DrawMarkers(Texture2D cell, int count)
        {
            for (int i = 0; i < count; i++)
                for (int dy = 0; dy < 6; dy++)
                    for (int dx = 0; dx < 6; dx++)
                    {
                        int x = 4 + i * 8 + dx;
                        if (x < cell.width) cell.SetPixel(x, 4 + dy, Color.white);
                    }
        }

        private static float Difference(Color32[] a, Color32[] b)
        {
            int n = a.Length, diff = 0, step = 3;
            int counted = 0;
            for (int i = 0; i < n; i += step, counted++)
            {
                int d = Mathf.Max(Mathf.Abs(a[i].r - b[i].r), Mathf.Abs(a[i].g - b[i].g), Mathf.Abs(a[i].b - b[i].b));
                if (d > 40) diff++;
            }
            return counted == 0 ? 0f : diff / (float)counted;
        }

        /// <summary>Counts the white marker squares in cell <paramref name="cellIndex"/> of a saved strip (equals cellIndex + 1 when intact).</summary>
        public static int CountMarkers(Texture2D strip, int cellIndex, int columns, int cellW, int cellH)
        {
            int rows = strip.height / cellH;
            int col = cellIndex % columns, row = cellIndex / columns;
            int ox = col * cellW, oy = (rows - 1 - row) * cellH;
            int n = 0;
            while (n < 40)
            {
                int cx = ox + 4 + n * 8 + 3, cy = oy + 4 + 3;
                if (cx >= strip.width) break;
                var c = strip.GetPixel(cx, cy);
                if (c.r < 0.99f || c.g < 0.99f || c.b < 0.99f) break;
                n++;
            }
            return n;
        }

        public static Texture2D Load(string path)
        {
            var t = new Texture2D(2, 2, TextureFormat.RGB24, false);
            t.LoadImage(File.ReadAllBytes(path));
            return t;
        }

        // ------------------------------------------------------------------ cameras

        private static Camera NewCam(string name, float fov)
        {
            var go = new GameObject(name);
            var cam = go.AddComponent<Camera>();
            cam.fieldOfView = fov;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = ClearColor;
            cam.nearClipPlane = 0.1f;
            cam.farClipPlane = 200f;
            cam.allowMSAA = false;
            var data = go.AddComponent<UniversalAdditionalCameraData>();
            data.renderPostProcessing = true;
            data.antialiasing = AntialiasingMode.None;
            cam.enabled = false;   // rendered by hand in Capture
            return cam;
        }

        /// <summary>Robot's facing on the ground plane (falls back to +Z).</summary>
        public static Vector3 Facing(Transform player)
        {
            var v = player.Find("Visual_Solid");
            Vector3 f = v != null ? v.forward : player.forward;
            f.y = 0f;
            return f.sqrMagnitude < 1e-4f ? Vector3.forward : f.normalized;
        }

        /// <summary>Camera at player - viewDir * distance, <paramref name="height"/> above the feet, looking along viewDir at chest height.</summary>
        public static Camera SideCam(Transform player, Vector3 viewDir, float distance = 4.5f, float height = 1.0f, float fov = 30f)
        {
            var cam = NewCam("StripSideCam", fov);
            viewDir = new Vector3(viewDir.x, 0f, viewDir.z).normalized;
            cam.gameObject.AddComponent<FrameStripFollow>().Follow = () =>
            {
                Vector3 p = player.position;
                cam.transform.position = p - viewDir * distance + Vector3.up * height;
                cam.transform.rotation = Quaternion.LookRotation(p + Vector3.up * 0.9f - cam.transform.position);
            };
            cam.GetComponent<FrameStripFollow>().Follow();
            return cam;
        }

        /// <summary>Front three-quarter view: yaw degrees off the robot's facing direction, pitch degrees above the horizon.</summary>
        public static Camera ThreeQuarterCam(Transform player, float yawFromFront = 35f, float pitch = 20f, float distance = 3.8f, float fov = 30f)
        {
            var cam = NewCam("StripThreeQuarterCam", fov);
            Vector3 dir = Quaternion.AngleAxis(yawFromFront, Vector3.up) * Facing(player);
            Vector3 offset = (dir * Mathf.Cos(pitch * Mathf.Deg2Rad) + Vector3.up * Mathf.Sin(pitch * Mathf.Deg2Rad)) * distance;
            cam.gameObject.AddComponent<FrameStripFollow>().Follow = () =>
            {
                Vector3 target = player.position + Vector3.up * 0.8f;
                cam.transform.position = target + offset;
                cam.transform.rotation = Quaternion.LookRotation(target - cam.transform.position);
            };
            cam.GetComponent<FrameStripFollow>().Follow();
            return cam;
        }

        /// <summary>The game's usual view: player + (0, 8.3, 7.6) looking at player + (0, 0.9, -0.6), FOV 48. Use with cropAround.</summary>
        public static Camera GameplayCam(Transform player)
        {
            var cam = NewCam("StripGameplayCam", 48f);
            cam.gameObject.AddComponent<FrameStripFollow>().Follow = () =>
            {
                Vector3 p = player.position;
                cam.transform.position = p + new Vector3(0f, 8.3f, 7.6f);
                cam.transform.rotation = Quaternion.LookRotation(p + new Vector3(0f, 0.9f, -0.6f) - cam.transform.position);
            };
            cam.GetComponent<FrameStripFollow>().Follow();
            return cam;
        }

        // ------------------------------------------------------------------ stage

        /// <summary>Loads Wing_A, selects chamber 1 and returns the player. Strips hide the south wall so side/front cameras see in.</summary>
        public static IEnumerator Stage(Action<StripStage> done, bool hideSouthWall = true)
        {
            Time.timeScale = 1f;
            yield return SceneIsolation.LoadWingA();
            var st = new StripStage { Mgr = ChamberManager.Instance };
            Assert.IsNotNull(st.Mgr, "ChamberManager missing from Wing_A");
            st.Mgr.SetCurrent(0);
            st.SM = UnityEngine.Object.FindFirstObjectByType<PlayerStateMachine>();
            Assert.IsNotNull(st.SM, "Player missing from Wing_A");
            st.Player = st.SM.gameObject;
            st.Motor = st.Player.GetComponent<PlayerMotor>();
            st.Carry = st.Player.GetComponent<PlayerCarry>();
            var slots = (ChamberManager.Slot[])typeof(ChamberManager)
                .GetField("chambers", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).GetValue(st.Mgr);
            st.Chamber = slots[0].instance.transform;
            if (hideSouthWall)
                foreach (var t in st.Chamber.GetComponentsInChildren<Transform>(true))
                    if (t.name == "Wall_South")
                        foreach (var r in t.GetComponentsInChildren<Renderer>(true)) r.enabled = false;
            done(st);
        }

        private static IEnumerator Frames(int n)
        {
            for (int i = 0; i < n; i++) yield return null;
        }

        private static IEnumerator Place(StripStage st, MatterState state, Vector3 pos)
        {
            if (state != MatterState.Solid) st.SM.ForceSwitch(state);
            st.Motor.Teleport(pos);
            yield return Frames(90);   // 1.5 s of fixed-step settling
        }

        private static GameObject CropAnchor(StripStage st)
        {
            var a = new GameObject("StripCropAnchor");
            a.transform.SetParent(st.Player.transform, false);
            a.transform.localPosition = new Vector3(0f, 0.8f, 0f);
            return a;
        }

        private static string StateName(MatterState s) { return s.ToString(); }

        // ------------------------------------------------------------------ standard strips

        /// <summary>10 cells, 2 frames apart, first cell one frame before the switch (t = -17 .. 283 ms), three-quarter view, 5 columns.</summary>
        public static IEnumerator MorphStrip(string ticket, MatterState from, MatterState to)
        {
            StripStage st = null;
            yield return Stage(s => st = s);
            Time.captureDeltaTime = 1f / 60f;
            Camera cam = null;
            try
            {
                yield return Place(st, from, new Vector3(0f, 0.1f, -2f));
                cam = ThreeQuarterCam(st.Player.transform);
                yield return Capture(ticket, "Morph_" + StateName(from) + "To" + StateName(to), cam, 10, 2, 480, 360, 5,
                    null, i => { if (i == 0) st.SM.TrySwitch(to); });
                Assert.AreEqual(to, st.SM.CurrentState, "switch " + from + " -> " + to + " was refused");
            }
            finally { Time.captureDeltaTime = 0f; if (cam != null) UnityEngine.Object.Destroy(cam.gameObject); }
        }

        /// <summary>
        /// C14: mid-air Gas -> Solid. Gas is teleported to feet y 5.2 m (ceiling colliders removed), switches to Solid at cell 0; 10 cells 3 frames (50 ms) apart (t = -17 .. 433 ms), so the strip
        /// reaches the 0.43 s point where the Animator must be in Fall. Three-quarter camera follows the player.
        /// </summary>
        public static IEnumerator MorphStripAirborne(string ticket)
        {
            StripStage st = null;
            yield return Stage(s => st = s);
            Time.captureDeltaTime = 1f / 60f;
            Camera cam = null;
            try
            {
                st.SM.TrySwitch(MatterState.Gas);   // not ForceSwitch: a forced shift would leave hazard-yellow particles in the strip
                // The ceiling (about 4 m) leaves no headroom for Solid above feet y ~2.2 and a 2.2 m drop lands in ~0.4 s, before the Fall pose is reached
                // (C12: 0.43 s). Strip-only: take the ceiling colliders away and start at 5.2 m.
                foreach (var c in st.Chamber.GetComponentsInChildren<Collider>(true)) if (c.name.Contains("Ceiling")) c.enabled = false;
                yield return Frames(40);   // let the Gas visual settle on the floor first, then lift: Gas sinks without Space, so teleport up and capture at once
                st.Motor.Teleport(new Vector3(0f, 5.2f, -2f));
                cam = ThreeQuarterCam(st.Player.transform, 35f, 15f, 5.5f, 30f);
                yield return Frames(1);
                Debug.Log("[C14] airborne start pos " + st.Player.transform.position + " grounded " + st.Motor.IsGrounded + " vel " + st.Motor.Velocity);
                yield return Capture(ticket, "MorphAirborne_GasToSolid", cam, 10, 3, 480, 360, 5,
                    null, i => { if (i >= 5) Debug.Log("[C14] airborne cell " + i + " y=" + st.Player.transform.position.y.ToString("F2") + " grounded=" + st.Motor.IsGrounded); if (i == 0) { st.SM.TrySwitch(MatterState.Solid); Debug.Log("[C14] airborne switch -> " + st.SM.CurrentState + " pos " + st.Player.transform.position); } });
                Assert.AreEqual(MatterState.Solid, st.SM.CurrentState, "airborne switch was refused");
            }
            finally { Time.captureDeltaTime = 0f; if (cam != null) UnityEngine.Object.Destroy(cam.gameObject); }
        }

        /// <summary>Same timing as MorphStrip, but the 320 x 320 window of a 1920 x 1080 gameplay-camera render around the player.</summary>
        public static IEnumerator MorphStripGameplay(string ticket, MatterState from, MatterState to)
        {
            StripStage st = null;
            yield return Stage(s => st = s, false);
            Time.captureDeltaTime = 1f / 60f;
            Camera cam = null;
            GameObject anchor = null;
            try
            {
                yield return Place(st, from, new Vector3(0f, 0.1f, -2f));
                cam = GameplayCam(st.Player.transform);
                anchor = CropAnchor(st);
                yield return Capture(ticket, "MorphGameplay_" + StateName(from) + "To" + StateName(to), cam, 10, 2, 320, 320, 5,
                    anchor.transform, i => { if (i == 0) st.SM.TrySwitch(to); });
                Assert.AreEqual(to, st.SM.CurrentState, "switch " + from + " -> " + to + " was refused");
            }
            finally
            {
                Time.captureDeltaTime = 0f;
                if (cam != null) UnityEngine.Object.Destroy(cam.gameObject);
                if (anchor != null) UnityEngine.Object.Destroy(anchor);
            }
        }

        private static IEnumerator PushSetup(StripStage st)
        {
            st.Motor.Teleport(new Vector3(5.35f, 0.1f, -4f));
            yield return Frames(90);
        }

        private static Camera PushCam(StripStage st)
        {
            // Wider than the 4.5 m default so the crate (2 m ahead at the start) is in frame.
            return SideCam(st.Player.transform, new Vector3(0f, 0f, -1f), 6.5f, 2.6f, 26f);   // C02: raised so the gas-tank prop in the foreground does not hide the robot
        }

        /// <summary>12 cells, 3 frames apart, starting when the input starts: approach, contact, first pushing steps.</summary>
        public static IEnumerator PushStrip(string ticket)
        {
            StripStage st = null;
            yield return Stage(s => st = s);
            Time.captureDeltaTime = 1f / 60f;
            Camera cam = null;
            try
            {
                yield return PushSetup(st);
                cam = PushCam(st);
                st.Motor.SetInputOverride(new Vector2(-1f, 0f), false);
                yield return Capture(ticket, "Push", cam, 12, 3, 480, 360, 6);
            }
            finally { Time.captureDeltaTime = 0f; st.Motor.ClearInputOverride(); if (cam != null) UnityEngine.Object.Destroy(cam.gameObject); }
        }

        /// <summary>8 cells, 2 frames apart, starting 2 frames before the input is released (after 1.5 s of steady pushing).</summary>
        public static IEnumerator PushReleaseStrip(string ticket)
        {
            StripStage st = null;
            yield return Stage(s => st = s);
            Time.captureDeltaTime = 1f / 60f;
            Camera cam = null;
            try
            {
                yield return PushSetup(st);
                cam = PushCam(st);
                st.Motor.SetInputOverride(new Vector2(-1f, 0f), false);
                yield return Capture(ticket, "PushRelease", cam, 8, 2, 480, 360, 4, null, null, 90,
                    f => { if (f == 1) st.Motor.ClearInputOverride(); });
            }
            finally { Time.captureDeltaTime = 0f; st.Motor.ClearInputOverride(); if (cam != null) UnityEngine.Object.Destroy(cam.gameObject); }
        }

        /// <summary>C02 detail view: 4 cells, 12 frames apart, tight zoom on the hands while pushing (palm / finger orientation check).</summary>
        public static IEnumerator PushHandsStrip(string ticket)
        {
            StripStage st = null;
            yield return Stage(s => st = s);
            Time.captureDeltaTime = 1f / 60f;
            Camera cam = null;
            try
            {
                yield return PushSetup(st);
                cam = SideCam(st.Player.transform, new Vector3(0f, 0f, -1f), 3.2f, 1.9f, 12f);
                st.Motor.SetInputOverride(new Vector2(-1f, 0f), false);
                yield return Capture(ticket, "PushHands", cam, 4, 12, 480, 360, 2, null, null, 75);
            }
            finally { Time.captureDeltaTime = 0f; st.Motor.ClearInputOverride(); if (cam != null) UnityEngine.Object.Destroy(cam.gameObject); }
        }

        /// <summary>C10: top-down close view of the hands on the crate face (palm flatness check), 2 cells.</summary>
        public static IEnumerator PushHandsTopStrip(string ticket)
        {
            StripStage st = null;
            yield return Stage(s => st = s);
            Time.captureDeltaTime = 1f / 60f;
            Camera cam = null;
            try
            {
                yield return PushSetup(st);
                cam = SideCam(st.Player.transform, new Vector3(0f, 0f, -1f), 3f, 2f, 14f);
                var follow = cam.GetComponent<FrameStripFollow>();
                var anim = st.Player.GetComponentInChildren<Animator>();
                follow.Follow = () =>
                {
                    var h = anim.GetBoneTransform(HumanBodyBones.LeftHand);
                    Vector3 c = h.position;
                    cam.transform.position = c + new Vector3(0.9f, 0.9f, 0.0f);
                    cam.transform.rotation = Quaternion.LookRotation(c - cam.transform.position, Vector3.right);
                };
                st.Motor.SetInputOverride(new Vector2(-1f, 0f), false);
                yield return Capture(ticket, "PushHandsTop", cam, 2, 20, 480, 360, 2, null, null, 75);
            }
            finally { Time.captureDeltaTime = 0f; st.Motor.ClearInputOverride(); if (cam != null) UnityEngine.Object.Destroy(cam.gameObject); }
        }

        /// <summary>8 cells, 6 frames apart, starting 1 s into the push: cadence.</summary>
        public static IEnumerator PushLoopStrip(string ticket)
        {
            StripStage st = null;
            yield return Stage(s => st = s);
            Time.captureDeltaTime = 1f / 60f;
            Camera cam = null;
            try
            {
                yield return PushSetup(st);
                cam = PushCam(st);
                st.Motor.SetInputOverride(new Vector2(-1f, 0f), false);
                yield return Capture(ticket, "PushLoop", cam, 8, 6, 480, 360, 4, null, null, 60);
            }
            finally { Time.captureDeltaTime = 0f; st.Motor.ClearInputOverride(); if (cam != null) UnityEngine.Object.Destroy(cam.gameObject); }
        }

        /// <summary>10 cells, 6 frames apart, starting at the pickup (the fuse lies 1 m in front of the player).</summary>
        public static IEnumerator PickupStrip(string ticket)
        {
            StripStage st = null;
            yield return Stage(s => st = s);
            Time.captureDeltaTime = 1f / 60f;
            Camera cam = null;
            GameObject fuse = null;
            try
            {
                st.Motor.Teleport(new Vector3(0f, 0.1f, -2f));
                yield return Frames(30);
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Puzzle/Fuse.prefab");
                Assert.IsNotNull(prefab, "Fuse prefab missing");
                Vector3 facing = Facing(st.Player.transform);
                fuse = UnityEngine.Object.Instantiate(prefab, st.Player.transform.position + facing * 1f + Vector3.up * 0.3f, Quaternion.identity);
                yield return Frames(60);   // let it settle on the floor
                cam = ThreeQuarterCam(st.Player.transform);
                Assert.IsTrue(st.Carry.TryPickup(), "fuse pickup failed");
                yield return Capture(ticket, "Pickup", cam, 10, 6, 480, 360, 5);
            }
            finally
            {
                Time.captureDeltaTime = 0f;
                if (cam != null) UnityEngine.Object.Destroy(cam.gameObject);
                if (fuse != null) UnityEngine.Object.Destroy(fuse);
            }
        }

        /// <summary>C10: 8 cells, 4 frames apart, side camera, robot running toward screen right (-X) at full speed.</summary>
        public static IEnumerator RunStrip(string ticket, string name = "Run")
        {
            StripStage st = null;
            yield return Stage(s => st = s);
            Time.captureDeltaTime = 1f / 60f;
            Camera cam = null;
            try
            {
                st.Motor.Teleport(new Vector3(5.6f, 0.1f, -2f));
                yield return Frames(60);
                cam = SideCam(st.Player.transform, new Vector3(0f, 0f, -1f), 4.5f, 1.0f, 30f);
                st.Motor.SetInputOverride(new Vector2(-1f, 0f), false);
                yield return Capture(ticket, name, cam, 8, 4, 480, 360, 4, null, null, 40);
                Debug.Log("[C10] run speed at end = " + st.Motor.Velocity.magnitude.ToString("F2") + " x=" + st.Player.transform.position.x.ToString("F2"));
            }
            finally { Time.captureDeltaTime = 0f; st.Motor.ClearInputOverride(); if (cam != null) UnityEngine.Object.Destroy(cam.gameObject); }
        }

        /// <summary>C10: shoulder / armpit close-up mid-run (side view, tight zoom on the upper body).</summary>
        public static IEnumerator ShoulderCloseup(string ticket)
        {
            StripStage st = null;
            yield return Stage(s => st = s);
            Time.captureDeltaTime = 1f / 60f;
            Camera cam = null;
            try
            {
                st.Motor.Teleport(new Vector3(5.6f, 0.1f, -2f));
                yield return Frames(60);
                cam = SideCam(st.Player.transform, new Vector3(0f, 0f, -1f), 3.0f, 1.25f, 20f);
                st.Motor.SetInputOverride(new Vector2(-1f, 0f), false);
                yield return Capture(ticket, "ShoulderRun", cam, 4, 5, 480, 480, 4, null, null, 50);
            }
            finally { Time.captureDeltaTime = 0f; st.Motor.ClearInputOverride(); if (cam != null) UnityEngine.Object.Destroy(cam.gameObject); }
        }

        /// <summary>C10: shoulders at push (side, tight), 4 cells.</summary>
        public static IEnumerator ShoulderPush(string ticket)
        {
            StripStage st = null;
            yield return Stage(s => st = s);
            Time.captureDeltaTime = 1f / 60f;
            Camera cam = null;
            try
            {
                yield return PushSetup(st);
                cam = SideCam(st.Player.transform, new Vector3(0f, 0f, -1f), 3.0f, 1.25f, 20f);
                st.Motor.SetInputOverride(new Vector2(-1f, 0f), false);
                yield return Capture(ticket, "ShoulderPush", cam, 4, 12, 480, 480, 4, null, null, 75);
            }
            finally { Time.captureDeltaTime = 0f; st.Motor.ClearInputOverride(); if (cam != null) UnityEngine.Object.Destroy(cam.gameObject); }
        }

        /// <summary>6 cells, 30 frames (0.5 s) apart, starting 1.5 s after spawn / switch: idle, blink.</summary>
        public static IEnumerator IdleStrip(string ticket, MatterState state)
        {
            StripStage st = null;
            yield return Stage(s => st = s);
            Time.captureDeltaTime = 1f / 60f;
            Camera cam = null;
            try
            {
                yield return Place(st, state, new Vector3(0f, 0.1f, -2f));
                cam = ThreeQuarterCam(st.Player.transform);
                yield return Capture(ticket, "Idle_" + StateName(state), cam, 6, 30, 480, 360, 3);
            }
            finally { Time.captureDeltaTime = 0f; if (cam != null) UnityEngine.Object.Destroy(cam.gameObject); }
        }


        /// <summary>C20: idle blink strip. Places the state, waits for the first natural blink (logs its time since the switch), then 8 cells 2 frames (33 ms) apart from the blink start.</summary>
        public static IEnumerator IdleBlinkStrip(string ticket, MatterState state, string name = null)
        {
            StripStage st = null;
            yield return Stage(s => st = s);
            Time.captureDeltaTime = 1f / 60f;
            Camera cam = null;
            try
            {
                yield return Place(st, state, new Vector3(0f, 0.1f, -2f));
                var eyes = st.Player.GetComponentInChildren<Stateless.FX.PlayerEyes>(true);
                cam = ThreeQuarterCam(st.Player.transform);
                int b0 = eyes.BlinkCount, f = 0;
                while (eyes.BlinkCount == b0 && f < 300) { yield return null; f++; }
                Debug.Log("[C20] first natural blink " + state + " " + (1.5f + f / 60f).ToString("0.00") + " s after the switch (BlinkCount " + b0 + " -> " + eyes.BlinkCount + ")");
                yield return Capture(ticket, name ?? ("IdleBlink_" + StateName(state)), cam, 8, 2, 480, 360, 4);
            }
            finally { Time.captureDeltaTime = 0f; if (cam != null) UnityEngine.Object.Destroy(cam.gameObject); }
        }

        // ------------------------------------------------------------------ C13: gas strips

        /// <summary>C13: idle strip in the gameplay camera (320 x 320 crop around the player, 6 cells 30 frames apart).</summary>
        public static IEnumerator IdleStripGameplay(string ticket, MatterState state, string name = null)
        {
            StripStage st = null;
            yield return Stage(s => st = s, false);
            Time.captureDeltaTime = 1f / 60f;
            Camera cam = null; GameObject anchor = null;
            try
            {
                yield return Place(st, state, new Vector3(0f, 0.1f, -2f));
                cam = GameplayCam(st.Player.transform);
                anchor = CropAnchor(st);
                yield return Capture(ticket, name ?? ("IdleGameplay_" + StateName(state)), cam, 6, 30, 320, 320, 3, anchor.transform);
            }
            finally { Time.captureDeltaTime = 0f; if (cam != null) UnityEngine.Object.Destroy(cam.gameObject); if (anchor != null) UnityEngine.Object.Destroy(anchor); }
        }

        /// <summary>C13: close-up idle (camera 1.8 m from the player), 6 cells 30 frames apart.</summary>
        public static IEnumerator IdleCloseStrip(string ticket, MatterState state)
        {
            StripStage st = null;
            yield return Stage(s => st = s);
            Time.captureDeltaTime = 1f / 60f;
            Camera cam = null;
            try
            {
                yield return Place(st, state, new Vector3(0f, 0.1f, -2f));
                cam = ThreeQuarterCam(st.Player.transform, 35f, 15f, 2.9f, 30f);
                yield return Capture(ticket, "IdleClose_" + StateName(state), cam, 6, 30, 480, 360, 3);
            }
            finally { Time.captureDeltaTime = 0f; if (cam != null) UnityEngine.Object.Destroy(cam.gameObject); }
        }

        /// <summary>C13: Gas flying at full speed along +x (optionally rising), gameplay crop, 8 cells 4 frames apart, after 1 s of flight.</summary>
        public static IEnumerator FlyStrip(string ticket, string name, bool rise)
        {
            StripStage st = null;
            yield return Stage(s => st = s, false);
            Time.captureDeltaTime = 1f / 60f;
            Camera cam = null; GameObject anchor = null;
            try
            {
                yield return Place(st, MatterState.Gas, new Vector3(-5f, 0.1f, -2f));
                cam = GameplayCam(st.Player.transform);
                anchor = CropAnchor(st);
                st.Motor.SetInputOverride(new Vector2(1f, 0f), rise);
                yield return Frames(rise ? 20 : 45);
                yield return Capture(ticket, name, cam, 8, 4, 320, 320, 4, anchor.transform);
                Debug.Log("[C13] fly strip " + name + " speed=" + st.Motor.Velocity + " pos=" + st.Player.transform.position);
            }
            finally
            {
                if (st != null && st.Motor != null) st.Motor.ClearInputOverride();
                Time.captureDeltaTime = 0f;
                if (cam != null) UnityEngine.Object.Destroy(cam.gameObject);
                if (anchor != null) UnityEngine.Object.Destroy(anchor);
            }
        }

        /// <summary>C12: waits (up to 8 s) for the Solid idle to start Idle_Fidget on its own, then 8 cells 8 frames apart from that moment.</summary>
        public static IEnumerator FidgetStrip(string ticket)
        {
            StripStage st = null;
            yield return Stage(s => st = s);
            Time.captureDeltaTime = 1f / 60f;
            Camera cam = null;
            try
            {
                st.Motor.Teleport(new Vector3(0f, 0.1f, -2f));
                yield return Frames(30);
                var anim = st.Player.GetComponentInChildren<Animator>();
                cam = ThreeQuarterCam(st.Player.transform);
                int waited = 0;
                while (!anim.GetCurrentAnimatorStateInfo(0).IsName("Idle_Fidget") && !(anim.IsInTransition(0) && anim.GetNextAnimatorStateInfo(0).IsName("Idle_Fidget")) && waited < 600) { waited++; yield return null; }
                Debug.Log("[C12] idle fidget started after " + (30 + waited) + " frames of idle (~" + ((30 + waited) / 60f).ToString("F1") + " s)");
                Assert.Less(waited, 600, "Idle_Fidget never started");
                yield return Capture(ticket, "IdleFidget", cam, 8, 15, 480, 360, 4);
            }
            finally { Time.captureDeltaTime = 0f; if (cam != null) UnityEngine.Object.Destroy(cam.gameObject); }
        }

        /// <summary>C12: fires SwitchRefused (the visual only listens to the event) at cell 0; 8 cells 2 frames apart.</summary>
        public static IEnumerator RefuseStrip(string ticket)
        {
            StripStage st = null;
            yield return Stage(s => st = s);
            Time.captureDeltaTime = 1f / 60f;
            Camera cam = null;
            try
            {
                st.Motor.Teleport(new Vector3(0f, 0.1f, -2f));
                yield return Frames(60);
                cam = ThreeQuarterCam(st.Player.transform);
                var fld = typeof(PlayerStateMachine).GetField("SwitchRefused", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
                yield return Capture(ticket, "Refuse", cam, 8, 2, 480, 360, 4, null,
                    i => { if (i == 0) ((Action<MatterState>)fld.GetValue(st.SM))?.Invoke(MatterState.Gas); });
            }
            finally { Time.captureDeltaTime = 0f; if (cam != null) UnityEngine.Object.Destroy(cam.gameObject); }
        }

        /// <summary>12 cells, 2 frames apart: switch a to b, then b to c after <paramref name="atMs"/> milliseconds.</summary>
        public static IEnumerator InterruptStrip(string ticket, MatterState a, MatterState b, MatterState c, int atMs)
        {
            StripStage st = null;
            yield return Stage(s => st = s);
            Time.captureDeltaTime = 1f / 60f;
            Camera cam = null;
            try
            {
                yield return Place(st, a, new Vector3(0f, 0.1f, -2f));
                cam = ThreeQuarterCam(st.Player.transform);
                int second = Mathf.Max(1, Mathf.RoundToInt(atMs / (1000f / 60f)));
                yield return Capture(ticket, "Interrupt_" + a + b + c + "_" + atMs + "ms", cam, 12, 2, 480, 360, 6, null,
                    null, 0, f =>
                    {
                        if (f == 0) st.SM.TrySwitch(b);
                        if (f == second) st.SM.TrySwitch(c);
                    });
            }
            finally { Time.captureDeltaTime = 0f; if (cam != null) UnityEngine.Object.Destroy(cam.gameObject); }
        }

        // ------------------------------------------------------------------ C16: eyes

        /// <summary>Close camera on the eyes: <paramref name="height"/> above the feet, <paramref name="distance"/> in front, yawed off the facing direction.</summary>
        public static Camera HeadCam(Transform player, float height, float distance, float yaw = 22f, float pitch = 12f, float fov = 30f)
        {
            var cam = NewCam("StripHeadCam", fov);
            Vector3 dir = Quaternion.AngleAxis(yaw, Vector3.up) * Facing(player);
            Vector3 offset = (dir * Mathf.Cos(pitch * Mathf.Deg2Rad) + Vector3.up * Mathf.Sin(pitch * Mathf.Deg2Rad)) * distance;
            cam.gameObject.AddComponent<FrameStripFollow>().Follow = () =>
            {
                Vector3 target = player.position + Vector3.up * height;
                cam.transform.position = target + offset;
                cam.transform.rotation = Quaternion.LookRotation(target - cam.transform.position);
            };
            cam.GetComponent<FrameStripFollow>().Follow();
            return cam;
        }

        /// <summary>
        /// C16: visor close-up mid-blink, Solid. 8 cells 4 frames (67 ms) apart; a held blink starts at frame 6 (cells 0-1 open, cell 2 closing, 3-5 closed),
        /// and the last cells (from cell 6) show the bare visor (eyes hidden by PlayerEyes.DebugHide) to prove nothing is baked into the texture.
        /// </summary>
        public static IEnumerator BlinkCloseup(string ticket)
        {
            StripStage st = null;
            yield return Stage(s => st = s);
            Time.captureDeltaTime = 1f / 60f;
            Camera cam = null;
            Stateless.FX.PlayerEyes eyes = null;
            try
            {
                yield return Place(st, MatterState.Solid, new Vector3(0f, 0.1f, -2f));
                eyes = st.Player.GetComponentInChildren<Stateless.FX.PlayerEyes>(true);
                cam = HeadCam(st.Player.transform, 1.42f, 1.15f, 22f, 8f, 28f);
                yield return Capture(ticket, "BlinkCloseup_Solid", cam, 8, 4, 480, 360, 4, null,
                    i => { if (i == 5) eyes.DebugHide = true; },
                    0, f => { if (f == 6) eyes.Express(Stateless.FX.EyeExpression.Blink, 0.12f); });
            }
            finally { Time.captureDeltaTime = 0f; if (eyes != null) eyes.DebugHide = false; if (cam != null) UnityEngine.Object.Destroy(cam.gameObject); }
        }

        /// <summary>C16: expression sheet for one form: neutral, blink, squint, wide, glance left, glance right (6 cells, 12 frames apart, held expressions).</summary>
        public static IEnumerator ExpressionSheet(string ticket, MatterState state)
        {
            StripStage st = null;
            yield return Stage(s => st = s);
            Time.captureDeltaTime = 1f / 60f;
            Camera cam = null;
            Stateless.FX.PlayerEyes eyes = null;
            try
            {
                yield return Place(st, state, new Vector3(0f, 0.1f, -2f));
                eyes = st.Player.GetComponentInChildren<Stateless.FX.PlayerEyes>(true);
                float h = state == MatterState.Solid ? 1.42f : state == MatterState.Liquid ? 0.22f : 0.82f;
                float d = state == MatterState.Solid ? 1.15f : 1.35f;
                cam = HeadCam(st.Player.transform, h, d, 22f, 14f, 28f);
                var seq = new Stateless.FX.EyeExpression?[]
                {
                    null, Stateless.FX.EyeExpression.Blink, Stateless.FX.EyeExpression.Squint, Stateless.FX.EyeExpression.Wide,
                    Stateless.FX.EyeExpression.GlanceLeft, Stateless.FX.EyeExpression.GlanceRight,
                };
                eyes.ClearExpression();
                yield return Capture(ticket, "Expressions_" + state, cam, 6, 12, 480, 360, 3, null,
                    i =>
                    {
                        eyes.ClearExpression();
                        if (i + 1 < seq.Length && seq[i + 1].HasValue) eyes.Express(seq[i + 1].Value, 0.6f);
                    });
            }
            finally { Time.captureDeltaTime = 0f; if (cam != null) UnityEngine.Object.Destroy(cam.gameObject); }
        }

        // ------------------------------------------------------------------ C17: death, reform, ground shadow

        /// <summary>C17: 10 cells, 2 frames apart, three-quarter: Kill at cell 0 (t = -17 .. 283 ms; the Death track is 250 ms).</summary>
        public static IEnumerator DeathStrip(string ticket, MatterState state)
        {
            StripStage st = null;
            yield return Stage(s => st = s);
            Time.captureDeltaTime = 1f / 60f;
            Camera cam = null;
            try
            {
                yield return Place(st, state, new Vector3(0f, 0.1f, -2f));
                cam = ThreeQuarterCam(st.Player.transform);
                var respawn = st.Player.GetComponent<PlayerRespawn>();
                yield return Capture(ticket, "Death_" + StateName(state), cam, 10, 2, 480, 360, 5, null, i => { if (i == 0) respawn.Kill("STRIP"); });
            }
            finally { Time.captureDeltaTime = 0f; if (cam != null) UnityEngine.Object.Destroy(cam.gameObject); }
        }

        /// <summary>C17: 10 cells, 2 frames apart, three-quarter, starting in the frame after Respawned (Reform t ~ 17 .. 317 ms of 350).</summary>
        public static IEnumerator ReformStrip(string ticket, MatterState state = MatterState.Solid)
        {
            StripStage st = null;
            yield return Stage(s => st = s);
            Time.captureDeltaTime = 1f / 60f;
            Camera cam = null;
            try
            {
                yield return Place(st, state, new Vector3(0f, 0.1f, -2f));
                cam = ThreeQuarterCam(st.Player.transform);
                var respawn = st.Player.GetComponent<PlayerRespawn>();
                respawn.Kill("STRIP");
                int guard = 0;
                while (respawn.IsDying && guard++ < 200) yield return null;   // respawn delay 0.8 s of game time; Reform starts in this frame
                yield return Capture(ticket, "Reform_" + StateName(state), cam, 10, 2, 480, 360, 5);
            }
            finally { Time.captureDeltaTime = 0f; if (cam != null) UnityEngine.Object.Destroy(cam.gameObject); }
        }

        /// <summary>
        /// C17: one gameplay-camera still (1920 x 1080 render, window around the player) of <paramref name="state"/> standing at chamber-local <paramref name="pos"/>.
        /// <paramref name="windowW"/> x <paramref name="windowH"/> is centred on a point <paramref name="anchorY"/> m above the floor under the player.
        /// </summary>
        public static IEnumerator ShadowStill(string ticket, string name, MatterState state, Vector3 pos, bool hover = false, int windowW = 320, int windowH = 320, float anchorY = 0.8f)
        {
            StripStage st = null;
            yield return Stage(s => st = s, true);   // south wall hidden: the stage camera sits outside it (the in-game FollowCamera fades it)
            Time.captureDeltaTime = 1f / 60f;
            Camera cam = null; GameObject anchor = null;
            try
            {
                yield return Place(st, state, pos);
                if (hover) { st.Motor.Teleport(new Vector3(pos.x, 2.8f, pos.z)); yield return Frames(2); }
                cam = GameplayCam(st.Player.transform);
                anchor = new GameObject("StripCropAnchor");
                anchor.transform.position = new Vector3(st.Player.transform.position.x, anchorY, st.Player.transform.position.z);
                yield return Capture(ticket, name, cam, 1, 1, windowW, windowH, 1, anchor.transform);
            }
            finally { Time.captureDeltaTime = 0f; if (cam != null) UnityEngine.Object.Destroy(cam.gameObject); if (anchor != null) UnityEngine.Object.Destroy(anchor); }
        }
    }
}
