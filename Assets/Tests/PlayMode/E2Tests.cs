using System.Collections;
using System.IO;
using NUnit.Framework;
using Stateless.Player;
using Stateless.World;
using UnityEngine;
using UnityEngine.TestTools;

namespace Stateless.Tests
{
    /// <summary>E2 presentation pass (all Explicit): Wing A stills -> Screenshots/WingA/E2. Run with --include-explicit true --filter E2_</summary>
    public class E2Tests
    {
        [UnityTearDown]
        public IEnumerator RestoreScene() { Time.captureDeltaTime = 0f; Time.timeScale = 1f; yield return SceneIsolation.RestoreEmpty(); }

        // ---------------------------------------------------------------- Wing A stills
        private static IEnumerator Shot(string name)
        {
            yield return new WaitForEndOfFrame();
            var tex = ScreenCapture.CaptureScreenshotAsTexture();
            Directory.CreateDirectory("Screenshots/WingA/E2");
            File.WriteAllBytes("Screenshots/WingA/E2/" + name + ".png", tex.EncodeToPNG());
            Debug.Log("[E2] shot " + name + " " + tex.width + "x" + tex.height);
            if (ZoomOn != null)
            {
                Vector3 sp = Camera.main.WorldToScreenPoint(ZoomOn.position + Vector3.up * 0.7f);
                Debug.Log("[E2] player screen " + name + " " + sp);
                int cw = 240, ch = 130;
                int x0 = Mathf.Clamp((int)sp.x - cw / 2, 0, tex.width - cw), y0 = Mathf.Clamp((int)sp.y - ch / 2, 0, tex.height - ch);
                var crop = new Texture2D(cw * 3, ch * 3, TextureFormat.RGB24, false);
                var src = tex.GetPixels(x0, y0, cw, ch);
                var small = new Texture2D(cw, ch, TextureFormat.RGB24, false); small.SetPixels(src); small.Apply();
                small.filterMode = FilterMode.Bilinear;
                var rt = RenderTexture.GetTemporary(cw * 3, ch * 3, 0);
                Graphics.Blit(small, rt);
                var prev = RenderTexture.active; RenderTexture.active = rt;
                crop.ReadPixels(new Rect(0, 0, cw * 3, ch * 3), 0, 0); crop.Apply();
                RenderTexture.active = prev; RenderTexture.ReleaseTemporary(rt);
                File.WriteAllBytes("Screenshots/WingA/E2/zoom_" + name + ".png", crop.EncodeToPNG());
                UnityEngine.Object.Destroy(crop); UnityEngine.Object.Destroy(small);
            }
            UnityEngine.Object.Destroy(tex);
        }

        public static Transform ZoomOn;

        private static IEnumerator Wait(float s) { yield return new WaitForSeconds(s); }

        [UnityTest, Explicit("Screenshots only"), Timeout(900000)]
        public IEnumerator E2_WingA_Stills()
        {
            Time.timeScale = 1f;
            yield return SceneIsolation.LoadWingA();
            var r = ChamberRig.FromScene();
            var b = r.Bot;
            ZoomOn = r.Player.transform;
            yield return Wait(1.5f);

            // ---- C1
            yield return Shot("c1_spawn");
            var plate1 = r.Get<PressurePlate>(0, "Plate_1");
            var door1 = r.Get<SlidingDoor>(0, "Door_1");
            yield return b.MoveTo(r.W(0, 5.0f, 0f, -2.0f));
            yield return b.MoveTo(r.W(0, 5.0f, 0f, -4.0f));
            yield return b.Hold(new Vector2(-1f, 0f), () => plate1.IsActive, 8f);
            yield return b.WaitFor(() => door1.Progress > 0.8f, 4f, "Door_1");
            yield return Wait(0.5f);
            yield return Shot("c1_mid_crate_on_plate");
            yield return b.MoveTo(r.W(0, 0f, 0f, -8.5f));
            yield return b.MoveTo(r.W(0, 0f, 0f, -11.6f));
            yield return Wait(1.5f);

            // ---- C2
            yield return Shot("c2_spawn");
            var socket2 = r.Get<LiquidSocket>(1, "Socket_2");
            var door2 = r.Get<SlidingDoor>(1, "Door_2");
            yield return b.Switch(MatterState.Liquid);
            yield return b.MoveTo(r.W(1, 3f, 0f, -4.5f));
            yield return b.MoveTo(r.W(1, 3f, 0f, -7.4f));
            yield return Shot("c2_mid_liquid_through_slot");
            yield return b.Switch(MatterState.Solid);
            yield return b.MoveTo(r.W(1, -2.5f, 0f, -8f));
            yield return b.MoveTo(r.W(1, -4f, 0f, -8f));
            yield return b.Switch(MatterState.Liquid);
            yield return b.WaitFor(() => socket2.IsActive, 2f, "Socket_2");
            yield return Wait(0.6f);
            yield return Shot("c2_mid_liquid_in_socket");
            yield return b.Switch(MatterState.Solid);
            yield return b.WaitFor(() => door2.Progress > 0.8f, 4f, "Door_2");
            yield return b.MoveTo(r.W(1, -1.5f, 0f, -11f));
            yield return b.MoveTo(r.W(1, 0f, 0f, -11.2f));
            yield return b.MoveTo(r.W(1, 0f, 0f, -13.6f));
            yield return Wait(1.5f);

            // ---- C3
            yield return Shot("c3_spawn");
            var lever3 = r.Get<ReleaseLever>(2, "Lever_3");
            var door3 = r.Get<SlidingDoor>(2, "Door_3");
            yield return b.Switch(MatterState.Gas);
            yield return b.FlyTo(r.W(2, 1f, 2.8f, -3.5f));
            yield return b.FlyTo(r.W(2, 1f, 2.8f, -5.7f));
            yield return Shot("c3_mid_gas_over_fan");
            yield return b.FlyTo(r.W(2, -0.5f, 2.9f, -10.75f));
            yield return b.FlyTo(r.W(2, 3.6f, 2.9f, -10.75f));
            yield return b.WaitFor(() => lever3.IsActive, 3f, "Lever_3");
            yield return Wait(0.5f);
            yield return Shot("c3_mid_gas_at_lever");
            yield return b.FlyTo(r.W(2, 0f, 1.0f, -10.6f));
            yield return b.Switch(MatterState.Solid);
            yield return b.WaitFor(() => door3.Progress > 0.8f, 4f, "Door_3");
            yield return b.MoveTo(r.W(2, 0f, 0f, -13.6f));
            yield return Wait(1.5f);

            // ---- C4
            yield return Shot("c4_spawn");
            yield return Routes.C4GasToLever(r);
            yield return Wait(0.5f);
            yield return Shot("c4_mid_gas_at_lever_heater_off");
            var door4 = r.Get<SlidingDoor>(3, "Door_4");
            yield return b.FlyTo(r.W(3, -4.6f, 0.7f, -9.4f));
            yield return b.Switch(MatterState.Solid);
            yield return b.MoveTo(r.W(3, -4.5f, 0f, -9.6f));
            r.Carry.TryPickup();
            yield return Wait(1.0f);
            yield return Shot("c4_mid_carrying_fuse");
            yield return b.Switch(MatterState.Liquid);
            yield return b.MoveTo(r.W(3, -5f, 0f, -9f));
            yield return b.MoveTo(r.W(3, -5f, 0f, -6.4f));
            yield return b.MoveTo(r.W(3, -5f, 0f, -4.5f));
            yield return b.Switch(MatterState.Solid);
            yield return b.MoveTo(r.W(3, 3f, 0f, -10.5f));
            r.Carry.TryApply();
            yield return b.WaitFor(() => door4.Progress > 0.8f, 4f, "Door_4");
            yield return Wait(0.4f);
            yield return Shot("c4_mid_fuse_socketed");
            yield return b.MoveTo(r.W(3, 0f, 0f, -10.5f));
            yield return b.MoveTo(r.W(3, 0f, 0f, -13.6f));
            yield return Wait(1.5f);

            // ---- C5
            yield return Shot("c5_spawn");
            yield return Routes.C5Circuit(r);
            yield return Wait(0.5f);
            yield return Shot("c5_mid_circuit_done");
            yield return Routes.C5LeverRoute(r);
            yield return Routes.C5CrateOn(r);
            yield return Wait(1.2f);
            yield return Shot("c5_mid_all_on_fan_running");
            yield return Routes.C5Exit(r);
            yield return Wait(1.5f);

            // ---- C6
            yield return Shot("c6_spawn");
            yield return b.MoveTo(r.W(5, 0f, 0f, -2.2f));
            yield return Wait(0.3f);
            yield return Shot("c6_mid_approach_exit");
            yield return b.MoveTo(r.W(5, 0f, 0f, -3.4f));
            yield return Wait(1.5f);
            yield return Shot("c6_end_card");
        }



        // ---------------------------------------------------------------- establishing glide strips
        private static IEnumerator Frames(int n) { for (int i = 0; i < n; i++) yield return null; }

        private static Texture2D Grab()
        {
            return ScreenCapture.CaptureScreenshotAsTexture();
        }

        internal static IEnumerator GlideStrip(ChamberRig r, int index, string file, string dir = "Screenshots/WingA/C20")
        {
            // park the player at the previous chamber's door, let the camera settle, then walk into the new chamber (teleport = the first entry)
            r.Mgr.SetCurrent(index - 1);
            r.SM.ForceSwitch(MatterState.Solid);
            r.Motor.Teleport(r.W(index - 1, 0f, 0.1f, -11.4f));
            yield return Wait(2.5f);
            Time.captureDeltaTime = 1f / 60f;
            r.Mgr.SetCurrent(index);
            r.Motor.Teleport(r.Mgr.CurrentSpawnWorld);
            int[] at = { 6, 15, 24, 36, 50, 74 };   // frames at 60 fps = 0.10, 0.25, 0.40, 0.60, 0.83, 1.23 s
            var cells = new Texture2D[at.Length];
            int f = 0;
            for (int c = 0; c < at.Length; c++)
            {
                while (f < at[c]) { yield return null; f++; }
                yield return new WaitForEndOfFrame();
                cells[c] = Grab();
                var cam = Camera.main.GetComponent<Stateless.Cameras.FollowCamera>();
                Debug.Log("[E2] glide c" + (index + 1) + " cell " + c + " frame " + f + " weight " + cam.GlideWeight.ToString("0.00") + " fov " + Camera.main.fieldOfView.ToString("0.0") + " cam " + Camera.main.transform.position + " pl " + r.Player.transform.position + " scr " + Screen.width + "x" + Screen.height + " robotPx " + (Camera.main.WorldToScreenPoint(r.Player.transform.position + Vector3.up * 1.65f).y - Camera.main.WorldToScreenPoint(r.Player.transform.position).y).ToString("0"));
            }
            Time.captureDeltaTime = 0f;
            int w = cells[0].width / 2, h = cells[0].height / 2;
            var sheet = new Texture2D(w * 3, h * 2, TextureFormat.RGB24, false);
            for (int c = 0; c < cells.Length; c++)
            {
                // C20: CPU 2x2 box downscale. The old Graphics.Blit through an sRGB RenderTexture re-encoded the already
                // sRGB screen pixels (double gamma), which made the strips look washed-out grey.
                var src = cells[c].GetPixels32(); int sw = cells[c].width;
                var small = new Texture2D(w, h, TextureFormat.RGB24, false);
                var dst = new Color32[w * h];
                for (int y = 0; y < h; y++)
                    for (int x = 0; x < w; x++)
                    {
                        Color32 p0 = src[(2 * y) * sw + 2 * x], p1 = src[(2 * y) * sw + 2 * x + 1], p2 = src[(2 * y + 1) * sw + 2 * x], p3 = src[(2 * y + 1) * sw + 2 * x + 1];
                        dst[y * w + x] = new Color32((byte)((p0.r + p1.r + p2.r + p3.r) / 4), (byte)((p0.g + p1.g + p2.g + p3.g) / 4), (byte)((p0.b + p1.b + p2.b + p3.b) / 4), 255);
                    }
                small.SetPixels32(dst); small.Apply();
                int cx = (c % 3) * w, cy = (1 - c / 3) * h;
                sheet.SetPixels(cx, cy, w, h, small.GetPixels());
                UnityEngine.Object.Destroy(small); UnityEngine.Object.Destroy(cells[c]);
            }
            sheet.Apply();
            Directory.CreateDirectory(dir);
            File.WriteAllBytes(dir + "/" + file + ".png", sheet.EncodeToPNG());
            UnityEngine.Object.Destroy(sheet);
        }

        [UnityTest, Explicit("Screenshots only"), Timeout(900000)]
        public IEnumerator E2_Glide()
        {
            Time.timeScale = 1f;
            yield return SceneIsolation.LoadWingA();
            var r = ChamberRig.FromScene();
            yield return Wait(1.5f);
            yield return GlideStrip(r, 2, "glide_c3");
            yield return GlideStrip(r, 4, "glide_c5");
        }

        [UnityTest, Explicit("Screenshots only"), Timeout(900000)]
        public IEnumerator E2_Quick()
        {
            Time.timeScale = 1f;
            yield return SceneIsolation.LoadWingA();
            var r = ChamberRig.FromScene();
            ZoomOn = r.Player.transform;
            r.Mgr.SetCurrent(2);
            r.SM.ForceSwitch(MatterState.Gas);
            r.Motor.Teleport(r.W(2, 3.6f, 2.9f, -10.75f));
            yield return Wait(3.0f);
            yield return Shot("q_c3_gas_at_lever");
            r.Mgr.SetCurrent(3);
            r.SM.ForceSwitch(MatterState.Gas);
            r.Motor.Teleport(r.W(3, -4.5f, 0.9f, -11.2f));
            yield return Wait(3.0f);
            yield return Shot("q_c4_gas_cage");
            r.Mgr.SetCurrent(1);
            r.SM.ForceSwitch(MatterState.Gas);
            r.Motor.Teleport(r.W(1, 0f, 1.0f, -5f));
            yield return Wait(3.0f);
            yield return Shot("q_c2_gas_wall");
        }
    }
}
