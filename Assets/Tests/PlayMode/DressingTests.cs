using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using Stateless.Player;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;

namespace Stateless.Tests
{
    /// <summary>T33: dressing never overlaps triggers / rails and keeps 1.5 m from puzzle objects; screenshot capture.</summary>
    public class DressingTests
    {
        private static readonly string[] Prefabs =
        {
            "Chamber_01_Intake", "Chamber_02_Seepage", "Chamber_03_Updraft",
            "Chamber_04_Relay", "Chamber_05_Junction", "Chamber_06_Exit",
        };
        private static readonly float[] Depth = { 10f, 12f, 12f, 12f, 16f, 6f };
        private static readonly HashSet<string> Structure = new HashSet<string> { "Shell", "Dressing", "Divider", "Cage", "Interior", "Wall_End" };

        private static float GapXZ(Bounds a, Bounds b)
        {
            float dx = Mathf.Max(0f, Mathf.Max(a.min.x - b.max.x, b.min.x - a.max.x));
            float dz = Mathf.Max(0f, Mathf.Max(a.min.z - b.max.z, b.min.z - a.max.z));
            return Mathf.Sqrt(dx * dx + dz * dz);
        }

        [UnityTest]
        public IEnumerator Dressing_ClearsTriggersRailsAndPuzzleObjects()
        {
            foreach (var pf in Prefabs)
            {
                var ch = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Chambers/" + pf + ".prefab"));
                yield return new WaitForFixedUpdate();
                Physics.SyncTransforms();
                var dress = ch.transform.Find("Dressing");
                Assert.IsNotNull(dress, pf + " has no Dressing");
                int envLayer = LayerMask.NameToLayer("Environment");
                var propColliders = new List<Collider>(dress.GetComponentsInChildren<Collider>());
                Assert.GreaterOrEqual(propColliders.Count, 2, pf + " needs floor props");
                foreach (var pc in propColliders)
                {
                    Assert.AreEqual(envLayer, pc.gameObject.layer, pf + " prop layer");
                    Assert.IsFalse(pc.isTrigger);
                }
                // Wall-mounted props carry no colliders.
                foreach (var g in new[] { "WallLights", "Pipes", "CableTrays", "HazardStripes" })
                {
                    var t = dress.Find(g);
                    Assert.IsNotNull(t, pf + " missing " + g);
                    Assert.AreEqual(0, t.GetComponentsInChildren<Collider>().Length, pf + " " + g + " must not have colliders");
                }
                Assert.GreaterOrEqual(dress.Find("WallLights").GetComponentsInChildren<Light>().Length, 4);

                foreach (Transform top in ch.transform)
                {
                    if (Structure.Contains(top.name)) continue;
                    foreach (var c in top.GetComponentsInChildren<Collider>())
                    {
                        if (c.isTrigger)
                            foreach (var pc in propColliders)
                                Assert.IsFalse(pc.bounds.Intersects(c.bounds), $"{pf}: prop {pc.name} intersects trigger {top.name}/{c.name}");
                    }
                    if (top.name.StartsWith("Sign") || top.name == "Checkpoint" || top.name == "LevelExit") continue;
                    var bs = new List<Bounds>();
                    foreach (var c in top.GetComponentsInChildren<Collider>()) bs.Add(c.bounds);
                    foreach (var r in top.GetComponentsInChildren<MeshRenderer>()) bs.Add(r.bounds);
                    foreach (var b in bs)
                        foreach (var pc in propColliders)
                            Assert.GreaterOrEqual(GapXZ(pc.bounds, b), 1.49f, $"{pf}: prop {pc.name} within 1.5 m of {top.name}");
                }
                Object.Destroy(ch);
                yield return null;
            }
        }

        [UnityTest, Explicit("Screenshots only")]
        public IEnumerator Capture_T33()
        {
            yield return UnityEditor.SceneManagement.EditorSceneManager.LoadSceneAsyncInPlayMode("Assets/Scenes/LookDev.unity",
                new UnityEngine.SceneManagement.LoadSceneParameters(UnityEngine.SceneManagement.LoadSceneMode.Single));
            yield return null;
            var cam = Camera.main;
            foreach (var n in new[] { "Divider", "Shell_Root" }) { var o = GameObject.Find(n); if (o != null) Object.Destroy(o); }
            yield return null;
            for (int i = 0; i < 6; i++)
            {
                var ch = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Chambers/" + Prefabs[i] + ".prefab"));
                float d = Depth[i];
                var pl = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Player/Player.prefab"), new Vector3(0f, 0.1f, -d * 0.4f), Quaternion.identity);
                yield return new WaitForSeconds(1.2f);
                yield return new WaitForEndOfFrame();
                cam.fieldOfView = 40f;
                cam.transform.position = new Vector3(0f, 26f, -d * 0.5f);
                cam.transform.rotation = Quaternion.Euler(90f, 180f, 0f);
                Shot(cam, $"T33_c{i + 1}_top");
                var south = ch.transform.Find("Shell/Wall_South");
                if (south != null) foreach (var r in south.GetComponentsInChildren<Renderer>()) r.enabled = false;
                pl.GetComponent<PlayerMotor>().Teleport(new Vector3(0f, 0.1f, -d * 0.4f));
                yield return new WaitForSeconds(0.8f);
                yield return new WaitForEndOfFrame();
                var p = pl.transform.position;
                cam.fieldOfView = 48f;
                cam.transform.position = p + new Vector3(0f, 8.3f, 7.6f);
                cam.transform.rotation = Quaternion.LookRotation(p + new Vector3(0f, 0.9f, -0.6f) - cam.transform.position);
                Shot(cam, $"T33_c{i + 1}_game");
                Object.Destroy(ch); Object.Destroy(pl);
                yield return null;
            }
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
    }
}
