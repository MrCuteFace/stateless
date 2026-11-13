using System.Collections;
using NUnit.Framework;
using Stateless.FX;
using Stateless.Player;
using Stateless.World;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;

namespace Stateless.Tests
{
    /// <summary>T30: puzzle element feedback. Real chamber prefabs, screenshot captures plus a few behaviour checks.</summary>
    public class FeedbackTests
    {
        private static GameObject Prefab(int n, string name) =>
            AssetDatabase.LoadAssetAtPath<GameObject>($"Assets/Prefabs/Chambers/Chamber_0{n}_{name}.prefab");

        private static IEnumerator LoadLookDev()
        {
            yield return UnityEditor.SceneManagement.EditorSceneManager.LoadSceneAsyncInPlayMode("Assets/Scenes/LookDev.unity",
                new UnityEngine.SceneManagement.LoadSceneParameters(UnityEngine.SceneManagement.LoadSceneMode.Single));
            yield return null;
            foreach (var n in new[] { "Divider", "Shell_Root" }) { var o = GameObject.Find(n); if (o != null) Object.Destroy(o); }
            yield return null;
        }

        private static GameObject SpawnPlayer(Vector3 pos) =>
            Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Player/Player.prefab"), pos, Quaternion.identity);

        private static void Aim(Camera cam, Vector3 target, Vector3 offset, float fov = 48f)
        {
            cam.fieldOfView = fov;
            cam.transform.position = target + offset;
            cam.transform.rotation = Quaternion.LookRotation(target - cam.transform.position);
        }

        private static void HideSouth(GameObject chamber)
        {
            var w = chamber.transform.Find("Shell/Wall_South");
            if (w != null) w.gameObject.SetActive(false);
        }

        private static void Shot(Camera cam, string name)
        {
            var rt = new RenderTexture(1920, 1080, 24, RenderTextureFormat.ARGB32);
            cam.targetTexture = rt;
            cam.Render();
            RenderTexture.active = rt;
            var tex = new Texture2D(1920, 1080, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, 1920, 1080), 0, 0);
            tex.Apply();
            RenderTexture.active = null;
            cam.targetTexture = null;
            System.IO.Directory.CreateDirectory("Screenshots/WingA");
            System.IO.File.WriteAllBytes("Screenshots/WingA/" + name + ".png", tex.EncodeToPNG());
            Object.Destroy(rt); Object.Destroy(tex);
        }

        [UnityTest, Explicit("Screenshots only")]
        public IEnumerator Capture_T30()
        {
            yield return LoadLookDev();
            var cam = Camera.main;

            // ---- Chamber 1: plate + cable + door-head dots ----
            var c1 = Object.Instantiate(Prefab(1, "Intake"));
            HideSouth(c1);
            var pl = SpawnPlayer(new Vector3(3f, 0.1f, -7f));
            yield return new WaitForSeconds(1f);
            yield return new WaitForEndOfFrame();
            Aim(cam, new Vector3(-1.5f, 1.5f, -6f), new Vector3(0f, 9.5f, 8.5f), 55f);
            Shot(cam, "T30_plate_off");
            pl.GetComponent<PlayerMotor>().Teleport(new Vector3(-4.2f, 0.12f, -4f));
            yield return new WaitForSeconds(1.2f);
            yield return new WaitForEndOfFrame();
            Aim(cam, new Vector3(-1.5f, 1.5f, -6f), new Vector3(0f, 9.5f, 8.5f), 55f);
            Shot(cam, "T30_plate_on");
            // Close-up on the door head.
            Aim(cam, new Vector3(0f, 3f, -9.7f), new Vector3(0f, 2.5f, 7f), 45f);
            Shot(cam, "T30_doorhead_c1");
            Object.Destroy(c1); Object.Destroy(pl);
            yield return null;

            // ---- Chamber 3: fan ----
            var c3 = Object.Instantiate(Prefab(3, "Updraft"));
            var fan = c3.transform.Find("Fan_3").GetComponent<DraftZone>();
            fan.SetPowered(true);
            if (!fan.IsRunning) fan.SetPowered(false);
            pl = SpawnPlayer(new Vector3(0f, 0.1f, -2f));
            HideSouth(c3);
            yield return new WaitForSeconds(1.5f);
            yield return new WaitForEndOfFrame();
            Aim(cam, new Vector3(3f, 1.8f, -8f), new Vector3(0f, 7f, 9f), 52f);
            Shot(cam, "T30_fan_running");
            Object.Destroy(c3); Object.Destroy(pl);
            yield return null;

            // ---- Chamber 4: heater on / off ----
            var c4 = Object.Instantiate(Prefab(4, "Relay"));
            var heater = c4.transform.Find("Heater_4").GetComponent<HazardZone>();
            pl = SpawnPlayer(new Vector3(0f, 0.1f, -2f));
            HideSouth(c4);
            yield return new WaitForSeconds(1.2f);
            yield return new WaitForEndOfFrame();
            Debug.Log("[T30] heater active at start = " + heater.IsActive);
            Aim(cam, new Vector3(-4.2f, 0.6f, -7f), new Vector3(0f, 6f, 6.5f), 50f);
            Shot(cam, "T30_heater_on");
            heater.SetPowered(false);                     // whichever polarity switches the zone off
            if (heater.IsActive) heater.SetPowered(true);
            Debug.Log("[T30] heater active after flip = " + heater.IsActive);
            yield return new WaitForSeconds(1.5f);
            yield return new WaitForEndOfFrame();
            Aim(cam, new Vector3(-4.2f, 0.6f, -7f), new Vector3(0f, 6f, 6.5f), 50f);
            Shot(cam, "T30_heater_off");
            Object.Destroy(c4); Object.Destroy(pl);
            yield return null;

            // ---- Chamber 2: liquid socket ----
            var c2 = Object.Instantiate(Prefab(2, "Seepage"));
            pl = SpawnPlayer(new Vector3(0f, 0.1f, -2f));
            HideSouth(c2);
            var psm = pl.GetComponent<PlayerStateMachine>();
            yield return new WaitForSeconds(0.8f);
            yield return new WaitForEndOfFrame();
            Aim(cam, new Vector3(-4f, 0.4f, -8f), new Vector3(0f, 9f, 2.5f), 45f);
            Shot(cam, "T30_socket_empty");
            psm.TrySwitch(MatterState.Liquid);
            yield return new WaitForSeconds(0.2f);
            pl.GetComponent<PlayerMotor>().Teleport(new Vector3(-4f, 0.12f, -8f));
            yield return new WaitForSeconds(0.2f);
            yield return new WaitForEndOfFrame();
            Aim(cam, new Vector3(-4f, 0.4f, -8f), new Vector3(0f, 9f, 2.5f), 45f);
            Shot(cam, "T30_socket_filled");
            yield return new WaitForSeconds(0.9f);
            yield return new WaitForEndOfFrame();
            Aim(cam, new Vector3(-4f, 0.4f, -8f), new Vector3(0f, 9f, 2.5f), 45f);
            Shot(cam, "T30_socket_filled_late");
            Object.Destroy(c2); Object.Destroy(pl);
            yield return null;

            // ---- Chamber 5: live wire + junction door head ----
            var c5 = Object.Instantiate(Prefab(5, "Junction"));
            HideSouth(c5);
            var wire = c5.transform.Find("Wire_5").GetComponent<HazardZone>();
            bool converted = false;
            wire.Converted += (a, b) => converted = true;
            pl = SpawnPlayer(new Vector3(0f, 0.1f, -2f));
            psm = pl.GetComponent<PlayerStateMachine>();
            yield return new WaitForSeconds(0.8f);
            yield return new WaitForEndOfFrame();
            Aim(cam, new Vector3(-4f, 0.5f, -9.45f), new Vector3(0f, 9.5f, 3f), 45f);
            Shot(cam, "T30_wire_idle");
            psm.TrySwitch(MatterState.Liquid);
            yield return new WaitForSeconds(0.2f);
            pl.GetComponent<PlayerMotor>().Teleport(new Vector3(-4f, 0.12f, -9.2f));
            float end = Time.time + 2f;
            while (!converted && Time.time < end) yield return null;
            yield return new WaitForSeconds(0.1f);
            yield return new WaitForEndOfFrame();
            Aim(cam, new Vector3(-4f, 0.5f, -9.45f), new Vector3(0f, 9.5f, 3f), 45f);
            Shot(cam, "T30_wire");
            Debug.Log("[T30] wire converted = " + converted);

            // Door head: nothing / plate only / door open.
            pl.GetComponent<PlayerMotor>().Teleport(new Vector3(0f, 0.1f, -2f));
            psm.ForceSwitch(MatterState.Solid);
            yield return new WaitForSeconds(0.8f);
            yield return new WaitForEndOfFrame();
            Aim(cam, new Vector3(0f, 3f, -15.7f), new Vector3(0f, 3.5f, 10f), 42f);
            Shot(cam, "T30_doorhead_c5_off");
            pl.GetComponent<PlayerMotor>().Teleport(new Vector3(2.3f, 0.12f, -3f));
            yield return new WaitForSeconds(1.2f);
            yield return new WaitForEndOfFrame();
            Aim(cam, new Vector3(0f, 3f, -15.7f), new Vector3(0f, 3.5f, 10f), 42f);
            Shot(cam, "T30_doorhead_c5_plate");
            c5.transform.Find("Door_5").GetComponent<SlidingDoor>().SetOpen(true);
            yield return new WaitForSeconds(1.5f);
            yield return new WaitForEndOfFrame();
            Aim(cam, new Vector3(0f, 3f, -15.7f), new Vector3(0f, 3.5f, 10f), 42f);
            Shot(cam, "T30_doorhead_c5_open");
            Object.Destroy(c5); Object.Destroy(pl);
        }

        [UnityTest]
        public IEnumerator Feedback_Heater_Glow_Drops_When_Off()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Puzzle/HeaterCoil.prefab");
            var holder = new GameObject("H"); holder.SetActive(false);
            var go = Object.Instantiate(prefab, holder.transform);
            holder.SetActive(true);
            var hz = go.GetComponent<HazardZone>();
            var fb = go.GetComponent<PuzzleFeedback>();
            Assert.IsNotNull(fb, "HeaterCoil has no PuzzleFeedback");
            var haze = go.transform.Find("Haze").GetComponent<ParticleSystem>();
            Assert.IsTrue(haze.emission.enabled);
            hz.SetPowered(false);
            if (hz.IsActive) hz.SetPowered(true);   // whichever polarity switches it off
            Assert.IsFalse(hz.IsActive);
            yield return new WaitForSeconds(1.3f);
            Assert.IsFalse(haze.emission.enabled, "haze should stop when the heater is off");
            Object.Destroy(holder);
        }

        [UnityTest]
        public IEnumerator DoorHeadLamps_Go_Green_When_Door_Opens()
        {
            var holder = new GameObject("H"); holder.SetActive(false);
            var doorGo = new GameObject("D");
            doorGo.transform.SetParent(holder.transform, false);
            var door = doorGo.AddComponent<SlidingDoor>();
            var head = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Puzzle/DoorHeadLamps.prefab"), holder.transform);
            var so = new SerializedObject(head.GetComponent<DoorHeadLamps>());
            so.FindProperty("door").objectReferenceValue = door;
            so.ApplyModifiedPropertiesWithoutUndo();
            holder.SetActive(true);
            yield return new WaitForSeconds(0.2f);
            var dot = head.transform.Find("Dot1").GetComponent<Renderer>();
            Color closed = dot.material.GetColor("_EmissionColor");
            door.SetOpen(true);
            yield return new WaitForSeconds(0.6f);
            Color open = dot.material.GetColor("_EmissionColor");
            Assert.Greater(open.g, closed.g + 0.5f, "open door lamp must be brighter green than closed");
            Assert.Greater(open.g, open.r, "open colour is green");
            Object.Destroy(holder);
        }
    }
}
