using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace Stateless.EditorTools
{
    // Builds the Wing A material library from PLAN.md section 2.1. Re-runnable: existing .mat assets are updated in place.
    public static class MaterialLibraryBuilder
    {
        const string Folder = "Assets/Art/Materials";
        const string LitShader = "Universal Render Pipeline/Lit";
        const string UnlitShader = "Universal Render Pipeline/Unlit";
        const string ParticleShader = "Universal Render Pipeline/Particles/Unlit";

        struct Spec
        {
            public string Name;
            public string Hex;
            public float Alpha;
            public float Metallic;
            public float Smoothness;
            // Emission: null Hex with EmissionEnabled = "enabled, black by default".
            public string EmissionHex;
            public float EmissionIntensity;
            public bool EmissionEnabled;
            public bool Transparent;
            public bool Unlit;
            public bool Particle;
        }

        static Spec Lit(string name, string hex, float metallic, float smooth)
        {
            return new Spec { Name = name, Hex = hex, Alpha = 1f, Metallic = metallic, Smoothness = smooth };
        }

        static Spec Em(string name, string hex, float metallic, float smooth, string emHex, float intensity)
        {
            return new Spec { Name = name, Hex = hex, Alpha = 1f, Metallic = metallic, Smoothness = smooth, EmissionHex = emHex, EmissionIntensity = intensity, EmissionEnabled = true };
        }

        static Spec Black(string name, string hex, float metallic, float smooth)
        {
            return new Spec { Name = name, Hex = hex, Alpha = 1f, Metallic = metallic, Smoothness = smooth, EmissionEnabled = true };
        }

        static readonly Spec[] Table =
        {
            Lit("M_Wall",        "#D9DEE4", 0f,   0.35f),
            Lit("M_Trim",        "#2B3440", 0.3f, 0.45f),
            Lit("M_Floor",       "#4C5868", 0.1f, 0.40f),
            Lit("M_FloorAlt",    "#566377", 0.1f, 0.40f),
            Lit("M_Metal",       "#8A94A3", 0.9f, 0.55f),
            Lit("M_Door",        "#56616F", 0.6f, 0.50f),
            new Spec { Name = "M_Glass", Hex = "#BFE9F5", Alpha = 0.18f, Metallic = 0f, Smoothness = 0.95f, Transparent = true },
            Lit("M_Hazard",      "#F2C230", 0f,   0.30f),
            // T37 P5: blast-door chevrons. Lemon yellow with a touch of emission so they hold their hue in the door's shade (plain M_Hazard reads as Solid orange there).
            Em("M_HazardDoor",   "#FFE21A", 0f,   0.30f, "#FFE21A", 0.35f),
            Black("M_AccentSolid",  "#FF9B2F", 0f, 0.40f),
            Lit("M_Crate",       "#E88A2A", 0.1f, 0.35f),
            Black("M_AccentLiquid", "#25C8F2", 0f, 0.50f),
            Black("M_AccentGas",    "#B68CFF", 0f, 0.45f),
            Em("M_Heater",       "#FF3B30", 0.5f, 0.4f,  "#FF3B30", 3.0f),
            Em("M_Cooler",       "#9FE8FF", 0.3f, 0.6f,  "#9FE8FF", 2.0f),
            Em("M_Electric",     "#FFE14A", 0f,   0.5f,  "#FFE14A", 4.0f),
            Black("M_SignalOff", "#3B4350", 0f, 0.4f),
            Em("M_LightWarm",    "#FFF2D6", 0f,   0.5f,  "#FFF2D6", 4.0f),
            Em("M_Screen",       "#0F2A33", 0f,   0.8f,  "#2A8AA0", 0.35f),
            Lit("M_RobotShell",  "#F2F2F7", 0.1f, 0.7f),
            Lit("M_RobotJoint",  "#3A3560", 0.4f, 0.5f),
            Em("M_RobotVisor",   "#0B1020", 0f,   0.9f,  "#39E6FF", 3.0f),
            new Spec { Name = "M_PlayerLiquid", Hex = "#25C8F2", Alpha = 0.78f, Metallic = 0f, Smoothness = 0.95f, EmissionHex = "#0E6F8F", EmissionIntensity = 0.6f, EmissionEnabled = true, Transparent = true },
            new Spec { Name = "M_PlayerGas",    Hex = "#D9CCFF", Alpha = 0.18f, Metallic = 0f, Smoothness = 0.2f,  EmissionHex = "#B68CFF", EmissionIntensity = 0.4f, EmissionEnabled = true, Transparent = true },
            new Spec { Name = "M_Void", Hex = "#0C1016", Alpha = 1f, Unlit = true },
            // Non-table extras from section 2 / T05 steps.
            Lit("M_Robot", "#FFFFFF", 0f, 0.5f),
            new Spec { Name = "M_Particle_Soft", Hex = "#FFFFFF", Alpha = 1f, Transparent = true, Particle = true },
        };

        [MenuItem("Stateless/WingA/Build Material Library")]
        public static void BuildMenu()
        {
            int n = Build();
            Debug.Log($"[WingA] Material library built: {n} materials in {Folder}");
        }

        // Creates or updates every material in the library. Returns the number of materials written.
        public static int Build()
        {
            EnsureFolder();
            bool linear = PlayerSettings.colorSpace == ColorSpace.Linear;
            int count = 0;
            foreach (var s in Table)
            {
                string path = $"{Folder}/{s.Name}.mat";
                Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
                if (s.Name == "M_PlayerLiquid") { count += BuildLiquidBlob(path) ? 1 : 0; continue; }   // C08: Stateless/LiquidBlob
                string shaderName = s.Particle ? ParticleShader : s.Unlit ? UnlitShader : LitShader;
                Shader shader = Shader.Find(shaderName);
                if (shader == null) throw new System.InvalidOperationException($"Shader not found: {shaderName}");

                if (mat == null)
                {
                    mat = new Material(shader) { name = s.Name };
                    AssetDatabase.CreateAsset(mat, path);
                }
                else if (mat.shader != shader && s.Name != "M_Robot")   // M_Robot is Stateless/RobotMorph (PlayerBuilder.BuildSolidVisual)
                {
                    mat.shader = shader;
                }

                // M_Robot is textured by PlayerBuilder.BuildSolidVisual; do not reset its base map/colour.
                if (s.Name == "M_Robot" && mat.shader != null && mat.shader.name == "Stateless/RobotMorph") { count++; continue; }

                Color baseCol = Srgb(s.Hex, s.Alpha, linear);
                mat.SetColor("_BaseColor", baseCol);
                if (mat.HasProperty("_Color")) mat.SetColor("_Color", baseCol);

                if (!s.Unlit && !s.Particle)
                {
                    mat.SetFloat("_Metallic", s.Metallic);
                    mat.SetFloat("_Smoothness", s.Smoothness);
                }

                if (!s.Unlit && !s.Particle)
                {
                    if (s.EmissionEnabled)
                    {
                        mat.EnableKeyword("_EMISSION");
                        // Without this, Unity can drop _EMISSION on reload when emission is black (EmissiveIsBlack).
                        mat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
                        Color em = Color.black;
                        if (s.EmissionHex != null)
                        {
                            Color e = Srgb(s.EmissionHex, 1f, linear);
                            em = new Color(e.r * s.EmissionIntensity, e.g * s.EmissionIntensity, e.b * s.EmissionIntensity, 1f);
                        }
                        mat.SetColor("_EmissionColor", em);
                    }
                    else
                    {
                        mat.DisableKeyword("_EMISSION");
                        mat.SetColor("_EmissionColor", Color.black);
                    }
                }

                if (s.Transparent) ApplyTransparent(mat);
                else ApplyOpaque(mat);

                EditorUtility.SetDirty(mat);
                count++;
            }

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            // Keyword state (_EMISSION, _SURFACE_TYPE_TRANSPARENT) can be dropped by a reimport of a freshly
            // created asset, so re-apply it from the table on the reloaded assets and save again.
            foreach (var s in Table)
            {
                string path = $"{Folder}/{s.Name}.mat";
                Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
                if (mat == null || s.Name == "M_PlayerLiquid") continue;
                bool wantEmission = !s.Unlit && !s.Particle && s.EmissionEnabled;
                if (wantEmission && !mat.IsKeywordEnabled("_EMISSION")) mat.EnableKeyword("_EMISSION");
                if (s.Transparent && !mat.IsKeywordEnabled("_SURFACE_TYPE_TRANSPARENT")) mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                EditorUtility.SetDirty(mat);
            }
            AssetDatabase.SaveAssets();

            // Re-import each file so the in-memory keyword state matches what is serialized on disk.
            foreach (var s in Table)
                AssetDatabase.ImportAsset($"{Folder}/{s.Name}.mat", ImportAssetOptions.ForceUpdate);
            return count;
        }

        // CHARACTER_PLAN 5.6 defaults. Colour properties are stored in the material's own (sRGB) space; Unity converts them for the shader.
        static bool BuildLiquidBlob(string path)
        {
            Shader shader = Shader.Find("Stateless/LiquidBlob");
            if (shader == null) throw new System.InvalidOperationException("Shader not found: Stateless/LiquidBlob");
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null) { mat = new Material(shader) { name = "M_PlayerLiquid" }; AssetDatabase.CreateAsset(mat, path); }
            else mat.shader = shader;
            mat.SetColor("_BaseColor", Hex("#25C8F2"));
            mat.SetColor("_DeepColor", Hex("#0E6F8F"));
            mat.SetColor("_RimColor", Hex("#9FE8FF"));
            mat.SetFloat("_Alpha", 0.82f);
            mat.SetFloat("_Wobble", 0.025f);
            mat.SetFloat("_Boil", 0f);
            mat.SetFloat("_Evap", 0f);
            mat.SetColor("_Tint", Hex("#B68CFF"));
            mat.SetFloat("_TintAmount", 0f);
            mat.SetFloat("_Gloss", 450f);
            mat.renderQueue = (int)RenderQueue.Transparent;
            EditorUtility.SetDirty(mat);
            return true;
        }

        static Color Hex(string h) { ColorUtility.TryParseHtmlString(h, out var c); return c; }

        static void ApplyTransparent(Material mat)
        {
            mat.SetFloat("_Surface", 1f);
            mat.SetFloat("_Blend", 0f);
            mat.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            mat.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            mat.SetFloat("_ZWrite", 0f);
            mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            mat.SetOverrideTag("RenderType", "Transparent");
            mat.renderQueue = (int)RenderQueue.Transparent;
        }

        static void ApplyOpaque(Material mat)
        {
            if (mat.HasProperty("_Surface")) mat.SetFloat("_Surface", 0f);
            mat.SetFloat("_SrcBlend", (float)BlendMode.One);
            mat.SetFloat("_DstBlend", (float)BlendMode.Zero);
            mat.SetFloat("_ZWrite", 1f);
            mat.DisableKeyword("_SURFACE_TYPE_TRANSPARENT");
            mat.SetOverrideTag("RenderType", "Opaque");
            mat.renderQueue = (int)RenderQueue.Geometry;
        }

        // PLAN values are sRGB hex. In a linear project the stored material value must be linear.
        static Color Srgb(string hex, float alpha, bool linear)
        {
            if (!ColorUtility.TryParseHtmlString(hex, out Color c))
                throw new System.FormatException($"Bad hex: {hex}");
            c.a = alpha;
            return linear ? c.linear : c;
        }

        static void EnsureFolder()
        {
            if (!AssetDatabase.IsValidFolder(Folder))
                AssetDatabase.CreateFolder("Assets/Art", "Materials");
        }
    }
}
