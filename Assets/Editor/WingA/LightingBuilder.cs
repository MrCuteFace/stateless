using System;
using System.Reflection;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Stateless.EditorTools
{
    /// <summary>T08: URP asset values, post-processing profile, LightingRig prefab, scene ambient/fog.</summary>
    public static class LightingBuilder
    {
        const string RpPath = "Assets/Settings/PC_RPAsset.asset";
        const string RendererPath = "Assets/Settings/PC_Renderer.asset";
        const string ProfilePath = "Assets/Settings/WingA_PostFX.asset";
        const string PrefabPath = "Assets/Prefabs/Systems/LightingRig.prefab";
        const string VoidMatPath = "Assets/Art/Materials/M_Void.mat";

        static Color Hex(string h) { ColorUtility.TryParseHtmlString(h, out var c); return c; }

        [MenuItem("Stateless/Lighting/Build All")]
        public static void BuildAll()
        {
            ApplyUrpSettings();
            BuildProfile();
            BuildRig();
            Debug.Log("[LightingBuilder] done");
        }

        static void SetProp(SerializedObject so, string name, Action<SerializedProperty> set)
        {
            var p = so.FindProperty(name);
            if (p == null) { Debug.LogWarning("[LightingBuilder] missing property " + name); return; }
            set(p);
        }

        public static void ApplyUrpSettings()
        {
            var rp = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(RpPath);
            var so = new SerializedObject(rp);
            SetProp(so, "m_MSAA", p => p.intValue = 4);
            SetProp(so, "m_SupportsHDR", p => p.boolValue = true);
            SetProp(so, "m_MainLightShadowmapResolution", p => p.intValue = 4096);
            SetProp(so, "m_ShadowDistance", p => p.floatValue = 45f);
            SetProp(so, "m_ShadowCascadeCount", p => p.intValue = 2);
            SetProp(so, "m_SoftShadowsSupported", p => p.boolValue = true);
            SetProp(so, "m_AdditionalLightsRenderingMode", p => p.intValue = 1); // PerPixel
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(rp);

            var rd = AssetDatabase.LoadAssetAtPath<ScriptableRendererData>(RendererPath);
            foreach (var f in rd.rendererFeatures)
            {
                if (f == null || f.GetType().Name != "ScreenSpaceAmbientOcclusion") continue;
                var fso = new SerializedObject(f);
                SetProp(fso, "m_Settings.Intensity", p => p.floatValue = 1.0f);
                SetProp(fso, "m_Settings.Radius", p => p.floatValue = 0.4f);
                SetProp(fso, "m_Settings.DirectLightingStrength", p => p.floatValue = 0.35f);
                SetProp(fso, "m_Settings.Downsample", p => p.boolValue = false);
                SetProp(fso, "m_Settings.AfterOpaque", p => p.boolValue = false);
                fso.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(f);
            }
            EditorUtility.SetDirty(rd);
            AssetDatabase.SaveAssets();
        }

        public static VolumeProfile BuildProfile()
        {
            var prof = AssetDatabase.LoadAssetAtPath<VolumeProfile>(ProfilePath);
            if (prof == null)
            {
                prof = ScriptableObject.CreateInstance<VolumeProfile>();
                AssetDatabase.CreateAsset(prof, ProfilePath);
            }
            // clear existing
            foreach (var c in prof.components.ToArray()) { prof.Remove(c.GetType()); if (c) UnityEngine.Object.DestroyImmediate(c, true); }

            var tm = prof.Add<Tonemapping>(true);
            tm.mode.Override(TonemappingMode.Neutral);

            var bl = prof.Add<Bloom>(true);
            bl.threshold.Override(0.95f);
            bl.intensity.Override(0.8f);
            bl.scatter.Override(0.6f);
            bl.highQualityFiltering.Override(true);

            var ca = prof.Add<ColorAdjustments>(true);
            ca.postExposure.Override(0.15f);
            ca.contrast.Override(10f);
            ca.saturation.Override(6f);

            var vg = prof.Add<Vignette>(true);
            vg.intensity.Override(0.25f);
            vg.smoothness.Override(0.45f);
            vg.color.Override(Color.black);

            foreach (var c in prof.components) { c.hideFlags = HideFlags.HideInInspector | HideFlags.HideInHierarchy; AssetDatabase.AddObjectToAsset(c, prof); }
            EditorUtility.SetDirty(prof);
            AssetDatabase.SaveAssets();
            return prof;
        }

        public static void BuildRig()
        {
            var prof = AssetDatabase.LoadAssetAtPath<VolumeProfile>(ProfilePath) ?? BuildProfile();

            var root = new GameObject("LightingRig");

            var key = new GameObject("Key");
            key.transform.SetParent(root.transform, false);
            key.transform.rotation = Quaternion.Euler(52, 205, 0);
            var kl = key.AddComponent<Light>();
            kl.type = LightType.Directional; kl.color = Hex("#FFF1DE"); kl.intensity = 1.3f;
            kl.shadows = LightShadows.Soft; kl.shadowStrength = 0.75f;

            var fill = new GameObject("Fill");
            fill.transform.SetParent(root.transform, false);
            fill.transform.rotation = Quaternion.Euler(35, 20, 0);
            var fl = fill.AddComponent<Light>();
            fl.type = LightType.Directional; fl.color = Hex("#7FA6FF"); fl.intensity = 0.25f;
            fl.shadows = LightShadows.None;

            var vol = new GameObject("GlobalVolume");
            vol.transform.SetParent(root.transform, false);
            var v = vol.AddComponent<Volume>();
            v.isGlobal = true; v.priority = 0; v.weight = 1f; v.sharedProfile = prof;

            var vp = GameObject.CreatePrimitive(PrimitiveType.Quad);
            vp.name = "VoidPlane";
            UnityEngine.Object.DestroyImmediate(vp.GetComponent<Collider>());
            vp.transform.SetParent(root.transform, false);
            // T37 P6: centred on the wing (chambers run z 0 to -70) and big enough to cover it with margin on every side.
            vp.transform.position = new Vector3(0, -0.6f, -35f);
            vp.transform.rotation = Quaternion.Euler(90, 0, 0);
            vp.transform.localScale = new Vector3(240, 240, 1);
            var mr = vp.GetComponent<MeshRenderer>();
            mr.sharedMaterial = AssetDatabase.LoadAssetAtPath<Material>(VoidMatPath);
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows = false;

            PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
            UnityEngine.Object.DestroyImmediate(root);
            AssetDatabase.SaveAssets();
        }

        /// <summary>Ambient gradient + linear fog. Scene builders call this.</summary>
        public static void ApplySceneSettings()
        {
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = Hex("#6B7A94");
            RenderSettings.ambientEquatorColor = Hex("#474F60");
            RenderSettings.ambientGroundColor = Hex("#23262E");
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogColor = Hex("#0C1016");
            RenderSettings.fogStartDistance = 28f;
            RenderSettings.fogEndDistance = 70f;
        }
    }
}
