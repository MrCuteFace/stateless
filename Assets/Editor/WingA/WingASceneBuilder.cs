using System.Collections.Generic;
using Stateless.Cameras;
using Stateless.World;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace Stateless.EditorTools
{
    /// <summary>T28: builds Wing_A.unity from scratch (PLAN 4.12).</summary>
    public static class WingASceneBuilder
    {
        public const string ScenePath = "Assets/Scenes/Wing_A.unity";

        static readonly string[] ChamberPrefabs =
        {
            "Chamber_01_Intake", "Chamber_02_Seepage", "Chamber_03_Updraft",
            "Chamber_04_Relay", "Chamber_05_Junction", "Chamber_06_Exit",
        };
        static readonly float[] ChamberZ = { 0f, -10f, -22f, -34f, -46f, -62f };

        [MenuItem("Stateless/Build/Wing A Scene")]
        public static void Build()
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            var player = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Player/Player.prefab"));
            player.name = "Player";
            player.transform.position = new Vector3(0f, 0.1f, -1.5f);

            var camGo = new GameObject("Main Camera") { tag = "MainCamera" };
            var cam = camGo.AddComponent<Camera>();
            camGo.AddComponent<AudioListener>();
            var data = camGo.AddComponent<UniversalAdditionalCameraData>();
            data.renderPostProcessing = true;
            data.antialiasing = AntialiasingMode.None;
            data.dithering = true; // T37 P6: breaks up the banding in the dark void/vignette gradient
            cam.clearFlags = CameraClearFlags.SolidColor;
            ColorUtility.TryParseHtmlString("#0C1016", out var bg);
            cam.backgroundColor = bg;
            cam.fieldOfView = 48f;
            cam.nearClipPlane = 0.1f; cam.farClipPlane = 120f;
            camGo.transform.position = new Vector3(0f, 6.4f, 3.6f); // E1: near the damped rest pose for the spawn
            camGo.transform.rotation = Quaternion.LookRotation(player.transform.position + Vector3.up * 0.9f + Vector3.back * -1.5f - camGo.transform.position);
            var follow = camGo.AddComponent<FollowCamera>();
            var fso = new SerializedObject(follow);
            fso.FindProperty("target").objectReferenceValue = player.transform;
            // T34: chamber framing so the far half of a chamber can be observed from the south half.
            fso.FindProperty("northBias").floatValue = 0.7f;
            // E1 per-chamber look-ahead: C3 (lever in the far loft) and C5 (circuit + loft behind dividers) get the most, the corridor none.
            var cb = fso.FindProperty("chamberNorthBias");
            float[] chamberBias = { 0.4f, 0.7f, 1.1f, 0.8f, 1.1f, 0f };
            cb.arraySize = chamberBias.Length;
            for (int i = 0; i < chamberBias.Length; i++) cb.GetArrayElementAtIndex(i).floatValue = chamberBias[i];
            fso.FindProperty("lookBiasExtra").floatValue = 0.5f;
            fso.FindProperty("fovBoost").floatValue = 3f;
            fso.ApplyModifiedPropertiesWithoutUndo();
            var fade = camGo.AddComponent<CameraOccluderFade>();
            var oso = new SerializedObject(fade);
            oso.FindProperty("target").objectReferenceValue = player.transform;
            oso.FindProperty("occluderMask").intValue = 1 << LayerMask.NameToLayer("Environment");
            oso.FindProperty("fadedAlpha").floatValue = 0.08f;
            oso.FindProperty("markerFadedAlpha").floatValue = 0.03f;
            oso.ApplyModifiedPropertiesWithoutUndo();

            var rig = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Systems/LightingRig.prefab"));
            rig.name = "LightingRig";

            var exteriorPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(ExteriorBuilder.PrefabPath);
            if (exteriorPrefab != null)
            {
                var ext = (GameObject)PrefabUtility.InstantiatePrefab(exteriorPrefab);
                ext.name = "WingExterior";
            }

            var systems = new GameObject("Systems");
            var mgr = systems.AddComponent<ChamberManager>();

            var slots = new List<ChamberManager.Slot>();
            for (int i = 0; i < ChamberPrefabs.Length; i++)
            {
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>($"Assets/Prefabs/Chambers/{ChamberPrefabs[i]}.prefab");
                var inst = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
                inst.transform.position = new Vector3(0f, 0f, ChamberZ[i]);
                slots.Add(new ChamberManager.Slot { prefab = prefab, instance = inst });
            }
            var mso = new SerializedObject(mgr);
            var arr = mso.FindProperty("chambers");
            arr.arraySize = slots.Count;
            for (int i = 0; i < slots.Count; i++)
            {
                var e = arr.GetArrayElementAtIndex(i);
                e.FindPropertyRelative("prefab").objectReferenceValue = slots[i].prefab;
                e.FindPropertyRelative("instance").objectReferenceValue = slots[i].instance;
                e.FindPropertyRelative("spawnLocal").vector3Value = new Vector3(0f, 0.1f, -1.5f); // PLAN 3: spawn local (0, 0.1, -1.5); array growth zero-inits it
            }
            mso.FindProperty("player").objectReferenceValue = player.GetComponent<Stateless.Player.PlayerStateMachine>();
            mso.ApplyModifiedPropertiesWithoutUndo();

            HudBuilder.Build();
            var hud = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(HudBuilder.PrefabPath));
            hud.name = "HUD";

            LightingBuilder.ApplySceneSettings();
            EditorSceneManager.SaveScene(scene, ScenePath);

            EditorBuildSettings.scenes = new[]
            {
                new EditorBuildSettingsScene(ScenePath, true),
                new EditorBuildSettingsScene("Assets/Scenes/JunctionRoom.unity", true),
            };
            AssetDatabase.SaveAssets();
        }
    }
}
