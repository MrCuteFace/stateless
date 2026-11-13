using System.Collections;
using System.IO;
using NUnit.Framework;
using Stateless.Player;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.TestTools;

namespace Stateless.Tests
{
    public class T16Capture
    {
        static void Shot(Camera cam, string name)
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
            Directory.CreateDirectory("Screenshots/WingA");
            File.WriteAllBytes("Screenshots/WingA/" + name + ".png", tex.EncodeToPNG());
            Object.Destroy(rt); Object.Destroy(tex);
        }

        static void Game(Camera cam, Vector3 p)
        {
            cam.transform.position = p + new Vector3(0, 8.3f, 7.6f);
            cam.transform.rotation = Quaternion.LookRotation(p + new Vector3(0, 0.9f, -0.6f) - cam.transform.position);
        }
        static void Close(Camera cam, Vector3 p)
        {
            cam.transform.position = p + new Vector3(0.6f, 1.2f, 2.9f);
            cam.transform.rotation = Quaternion.LookRotation(p + new Vector3(0, 0.35f, 0) - cam.transform.position);
        }

        [UnityTest]
        public IEnumerator Capture_T16()
        {
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode("Assets/Scenes/LookDev.unity", new UnityEngine.SceneManagement.LoadSceneParameters(UnityEngine.SceneManagement.LoadSceneMode.Single));
            yield return null;
            var cam = Camera.main;
            var dv = GameObject.Find("Divider"); if (dv != null) Object.Destroy(dv);
            foreach (var r in GameObject.Find("Shell_Root").GetComponentsInChildren<Renderer>()) if (r.bounds.center.z > -0.8f) r.enabled = false;
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Player/Player.prefab");
            var pl = Object.Instantiate(prefab, new Vector3(0, 0.05f, -5f), Quaternion.identity);
            var sm = pl.GetComponent<PlayerStateMachine>();
            var motor = pl.GetComponent<PlayerMotor>();
            yield return new WaitForSeconds(1.0f);
            var p = pl.transform.position;
            yield return new WaitForEndOfFrame();
            Game(cam, p); Shot(cam, "T16_state_solid");
            Close(cam, p); Shot(cam, "T16_close_solid");

            sm.ForceSwitch(MatterState.Liquid);
            motor.Teleport(new Vector3(2f, 0.05f, -5f));
            yield return new WaitForSeconds(1.2f);
            yield return new WaitForEndOfFrame();
            p = pl.transform.position;
            Game(cam, p); Shot(cam, "T16_state_liquid");
            Close(cam, p); Shot(cam, "T16_close_liquid");
            motor.SetInputOverride(new Vector2(1f, 0f), false);
            yield return new WaitForSeconds(0.45f);
            yield return new WaitForEndOfFrame();
            p = pl.transform.position; Debug.Log("[T16] moving pos " + p + " v " + motor.Velocity + " blobScale " + pl.transform.Find("Visual_Liquid/Blob").localScale + " rot " + pl.transform.Find("Visual_Liquid/Blob").localEulerAngles + " grounded " + motor.IsGrounded);
            Game(cam, p); Shot(cam, "T16_state_liquid_moving");
            Close(cam, p); Shot(cam, "T16_close_liquid_moving");
            motor.ClearInputOverride();
            yield return new WaitForSeconds(1.0f);

            motor.Teleport(new Vector3(0, 0.05f, -5f));
            sm.ForceSwitch(MatterState.Gas);
            yield return new WaitForSeconds(3.0f);
            yield return new WaitForEndOfFrame();
            p = pl.transform.position;
            Game(cam, p); Shot(cam, "T16_state_gas");
            Close(cam, p); Shot(cam, "T16_close_gas");
            var mist = pl.transform.Find("Visual_Gas").GetComponent<ParticleSystem>();
            var ps = new ParticleSystem.Particle[200]; int n = mist.GetParticles(ps); Vector3 mn = new Vector3(9e9f,9e9f,9e9f), mx = -mn;
            for (int i = 0; i < n; i++) { mn = Vector3.Min(mn, ps[i].position); mx = Vector3.Max(mx, ps[i].position); }
            Debug.Log("[T16] mist n=" + n + " min " + mn + " max " + mx + " player " + pl.transform.position);
            Debug.Log("[T16] gas pos " + pl.transform.position);
            Object.Destroy(pl);
        }
    }
}
