using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace Stateless.EditorTools
{
    public static class LookDevBuilder
    {
        const string ScenePath = "Assets/Scenes/LookDev.unity";

        [MenuItem("Stateless/Build/LookDev Scene")]
        public static void Build()
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var rig = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Systems/LightingRig.prefab"));
            rig.name = "LightingRig";

            var shell = new GameObject("Shell_Root");
            WingAKit.Shell(shell.transform, 10f, true);

            var div = new GameObject("Divider").transform;
            string[] pieces = { "Wall_2m", "Wall_Glass_2m", "Wall_Slot_2m", "Wall_Vent_2m", "Wall_2m", "Wall_2m" };
            for (int i = 0; i < pieces.Length; i++)
                WingAKit.Place(pieces[i], div, new Vector3(5f - 2f * i, 0f, -5f), 0f);

            var camGo = new GameObject("Main Camera") { tag = "MainCamera" };
            var cam = camGo.AddComponent<Camera>();
            camGo.AddComponent<AudioListener>();
            var data = camGo.AddComponent<UniversalAdditionalCameraData>();
            data.renderPostProcessing = true;
            data.antialiasing = AntialiasingMode.None;
            cam.clearFlags = CameraClearFlags.SolidColor;
            ColorUtility.TryParseHtmlString("#0C1016", out var c);
            cam.backgroundColor = c;
            cam.fieldOfView = 48f;
            cam.nearClipPlane = 0.1f; cam.farClipPlane = 120f;
            camGo.transform.position = new Vector3(0, 8.3f, 2.6f);
            camGo.transform.rotation = Quaternion.LookRotation(new Vector3(0, 0.9f, -5.6f) - camGo.transform.position);

            LightingBuilder.ApplySceneSettings();
            EditorSceneManager.SaveScene(scene, ScenePath);
        }

        public static void SetCamera(float x, float y, float z, float tx, float ty, float tz)
        {
            var cam = Camera.main;
            cam.transform.position = new Vector3(x, y, z);
            cam.transform.rotation = Quaternion.LookRotation(new Vector3(tx, ty, tz) - cam.transform.position);
        }
    }
}
