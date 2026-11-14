using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace Stateless.EditorTools
{
    // Generates the four procedural VFX textures of PLAN.md 5.6 and the particle materials of T15.
    // Re-runnable: PNGs are overwritten, existing .mat assets are updated in place.
    public static class VfxTextureBuilder
    {
        const string TextureFolder = "Assets/Art/Textures";
        const string MaterialFolder = "Assets/Art/Materials";
        const string ParticleShader = "Universal Render Pipeline/Particles/Unlit";
        const int Size = 128;

        [MenuItem("Stateless/Kit/Build VFX Textures and Particle Materials")]
        public static void BuildMenu() => Build();

        public static int Build()
        {
            if (!AssetDatabase.IsValidFolder(TextureFolder))
                throw new System.InvalidOperationException($"Missing folder {TextureFolder}");

            WritePng("T_SoftCircle", SoftCircle);
            WritePng("T_Ring", Ring);
            WritePng("T_Streak", Streak);
            WritePng("T_Spark", Spark);
            WriteShadowDisc();
            WriteCloudPuff();
            AssetDatabase.Refresh();

            // Material name, texture name, additive
            BuildMaterial("M_Particle_Soft", "T_SoftCircle", false);
            BuildMaterial("M_Particle_Ring", "T_Ring", false);
            BuildMaterial("M_Particle_Streak", "T_Streak", true);
            BuildMaterial("M_Particle_Spark", "T_Spark", true);

            // C13: gas cloud materials. M_GasCloud = alpha-blended cloud puffs, M_GasCore = additive HDR core glow.
            BuildMaterial("M_GasCloud", "T_CloudPuff", false);
            BuildMaterial("M_GasCore", "T_SoftCircle", true, new Color(0.66f, 0.50f, 1f) * 1.05f, 3010);   // E2: deeper violet and lower so the core no longer blows out to a white lamp on bright surfaces   // spec #E9DCFF x 2.2 blew out to a white lamp under bloom; violet-white x 1.25, drawn after the body

            AssetDatabase.SaveAssets();
            // The URP particle shader resets the custom queue on import; set it last: the core draws after the cloud body.
            var core = AssetDatabase.LoadAssetAtPath<Material>($"{MaterialFolder}/M_GasCore.mat");
            core.renderQueue = 3010;
            EditorUtility.SetDirty(core);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            return 6;
        }

        // ---- Textures -------------------------------------------------------------------

        // Normalised coordinates: u, v in [-1, 1], r = distance from centre (1 at the edge midpoint).
        internal static void WritePng(string name, System.Func<float, float, float, float> alphaFn)
        {
            var tex = new Texture2D(Size, Size, TextureFormat.RGBA32, false);
            float half = Size * 0.5f;
            for (int y = 0; y < Size; y++)
            {
                for (int x = 0; x < Size; x++)
                {
                    float u = (x + 0.5f - half) / half;
                    float v = (y + 0.5f - half) / half;
                    float r = Mathf.Sqrt(u * u + v * v);
                    float a = Mathf.Clamp01(alphaFn(u, v, r));
                    tex.SetPixel(x, y, new Color(1f, 1f, 1f, a));
                }
            }
            tex.Apply();
            byte[] png = tex.EncodeToPNG();
            Object.DestroyImmediate(tex);

            string assetPath = $"{TextureFolder}/{name}.png";
            string full = Path.GetFullPath(assetPath);
            File.WriteAllBytes(full, png);
            AssetDatabase.ImportAsset(assetPath, ImportAssetOptions.ForceUpdate);

            var importer = (TextureImporter)AssetImporter.GetAtPath(assetPath);
            importer.textureType = TextureImporterType.Default;
            importer.alphaSource = TextureImporterAlphaSource.FromInput;
            importer.alphaIsTransparency = true;
            importer.wrapMode = TextureWrapMode.Clamp;
            importer.filterMode = FilterMode.Bilinear;
            importer.mipmapEnabled = false;
            importer.isReadable = false;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            importer.maxTextureSize = Size;
            importer.SaveAndReimport();
        }

        /// <summary>C17: T_ShadowDisc, the contact-shadow mask: full alpha out to r = 0.55, smoothstep to 0 at r = 1. (T_SoftCircle is a gaussian: at 0.45 alpha the part outside the robot's feet was invisible.)</summary>
        internal static void WriteShadowDisc()
        {
            WritePng("T_ShadowDisc", (u, v, r) => { float t = Mathf.Clamp01((r - 0.55f) / 0.45f); return 1f - t * t * (3f - 2f * t); });
        }

        // ---- C13: T_CloudPuff ------------------------------------------------------------

        // 512 x 512 atlas of four 256 x 256 puffs: white RGB, alpha = softcircle(r)^1.5 x (0.55 + 0.45 x fbm(uv x 3 + seed)), four seeds.
        const int PuffCell = 256;

        static float Hash2(int x, int y, int seed)
        {
            unchecked
            {
                uint h = (uint)(x * 374761393 + y * 668265263 + seed * 1442695041);
                h = (h ^ (h >> 13)) * 1274126177u;
                h ^= h >> 16;
                return (h & 0xFFFFFF) / (float)0x1000000;
            }
        }

        static float ValueNoise(float x, float y, int seed)
        {
            int xi = Mathf.FloorToInt(x), yi = Mathf.FloorToInt(y);
            float fx = x - xi, fy = y - yi;
            fx = fx * fx * (3f - 2f * fx); fy = fy * fy * (3f - 2f * fy);
            float a = Hash2(xi, yi, seed), b = Hash2(xi + 1, yi, seed), c = Hash2(xi, yi + 1, seed), d = Hash2(xi + 1, yi + 1, seed);
            return Mathf.Lerp(Mathf.Lerp(a, b, fx), Mathf.Lerp(c, d, fx), fy);
        }

        static float Fbm(float x, float y, int seed)
        {
            float sum = 0f, amp = 0.5f, norm = 0f;
            for (int o = 0; o < 4; o++)
            {
                sum += amp * ValueNoise(x, y, seed + o * 17);
                norm += amp;
                x *= 2.03f; y *= 2.03f; amp *= 0.5f;
            }
            return sum / norm;
        }

        static void WriteCloudPuff()
        {
            int size = PuffCell * 2;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            var px = new Color[size * size];
            for (int cellY = 0; cellY < 2; cellY++)
                for (int cellX = 0; cellX < 2; cellX++)
                {
                    int seed = 11 + cellX * 3 + cellY * 7;
                    for (int y = 0; y < PuffCell; y++)
                        for (int x = 0; x < PuffCell; x++)
                        {
                            float u = (x + 0.5f) / PuffCell * 2f - 1f;
                            float v = (y + 0.5f) / PuffCell * 2f - 1f;
                            float r = Mathf.Sqrt(u * u + v * v);
                            float soft = Mathf.Pow(Mathf.Clamp01(1f - r), 1.5f);
                            float n = Fbm((u * 0.5f + 0.5f) * 3f + seed * 1.7f, (v * 0.5f + 0.5f) * 3f + seed * 0.9f, seed);
                            // fbm is centred near 0.5 with a narrow spread; stretch it so the puffs read as billows rather than a soft disc
                            n = Mathf.Clamp01((n - 0.5f) * 2.2f + 0.5f);
                            float a = Mathf.Clamp01(soft * (0.55f + 0.45f * n));
                            px[(cellY * PuffCell + y) * size + cellX * PuffCell + x] = new Color(1f, 1f, 1f, a);
                        }
                }
            tex.SetPixels(px);
            tex.Apply();
            byte[] png = tex.EncodeToPNG();
            Object.DestroyImmediate(tex);

            string assetPath = $"{TextureFolder}/T_CloudPuff.png";
            File.WriteAllBytes(Path.GetFullPath(assetPath), png);
            AssetDatabase.ImportAsset(assetPath, ImportAssetOptions.ForceUpdate);
            var importer = (TextureImporter)AssetImporter.GetAtPath(assetPath);
            importer.textureType = TextureImporterType.Default;
            importer.alphaSource = TextureImporterAlphaSource.FromInput;
            importer.alphaIsTransparency = true;
            importer.wrapMode = TextureWrapMode.Clamp;
            importer.filterMode = FilterMode.Bilinear;
            importer.mipmapEnabled = false;
            importer.isReadable = false;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            importer.maxTextureSize = size;
            importer.SaveAndReimport();
        }

        static float SmoothStep(float e0, float e1, float x)
        {
            float t = Mathf.Clamp01((x - e0) / (e1 - e0));
            return t * t * (3f - 2f * t);
        }

        // alpha = (1 - r)^2
        static float SoftCircle(float u, float v, float r)
        {
            float f = Mathf.Clamp01(1f - r);
            return f * f;
        }

        // Ring at r = 0.8, width 0.12 (half-width 0.06), soft edges.
        static float Ring(float u, float v, float r)
        {
            float d = Mathf.Abs(r - 0.8f);
            return 1f - SmoothStep(0.03f, 0.06f, d);
        }

        // Vertical line filling the quad width with a soft falloff (the emitter keeps the quad thin), soft ends.
        static float Streak(float u, float v, float r)
        {
            float across = 1f - SmoothStep(0.0f, 1.0f, Mathf.Abs(u)); // soft across the whole (thin) quad so a 0.06 m streak stays visible
            float along = 1f - SmoothStep(0.25f, 1.0f, Mathf.Abs(v));   // C19a R1: softer ends (was 0.7)
            return across * along;
        }

        // Four-point star: thin horizontal and vertical arms plus a small glow at the centre.
        static float Spark(float u, float v, float r)
        {
            float ax = Mathf.Abs(u);
            float ay = Mathf.Abs(v);
            float armH = Mathf.Clamp01(1f - ay / 0.06f) * Mathf.Pow(Mathf.Clamp01(1f - ax), 1.5f);
            float armV = Mathf.Clamp01(1f - ax / 0.06f) * Mathf.Pow(Mathf.Clamp01(1f - ay), 1.5f);
            float glow = Mathf.Pow(Mathf.Clamp01(1f - r / 0.25f), 2f);
            return Mathf.Max(glow, Mathf.Max(armH, armV));
        }

        // ---- Materials ------------------------------------------------------------------

        static void BuildMaterial(string matName, string texName, bool additive, Color? color = null, int queue = (int)RenderQueue.Transparent)
        {
            Shader shader = Shader.Find(ParticleShader);
            if (shader == null) throw new System.InvalidOperationException($"Shader not found: {ParticleShader}");

            string path = $"{MaterialFolder}/{matName}.mat";
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                mat = new Material(shader) { name = matName };
                AssetDatabase.CreateAsset(mat, path);
            }
            else if (mat.shader != shader)
            {
                mat.shader = shader;
            }

            var tex = AssetDatabase.LoadAssetAtPath<Texture2D>($"{TextureFolder}/{texName}.png");
            if (tex == null) throw new System.InvalidOperationException($"Missing texture {texName}");

            mat.SetTexture("_BaseMap", tex);
            Color col = color ?? Color.white;
            mat.SetColor("_BaseColor", col);
            if (mat.HasProperty("_Color")) mat.SetColor("_Color", col);

            mat.SetFloat("_Surface", 1f);
            mat.SetFloat("_ZWrite", 0f);
            mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            mat.SetOverrideTag("RenderType", "Transparent");
            mat.renderQueue = queue;

            if (additive)
            {
                mat.SetFloat("_Blend", 2f);
                mat.SetFloat("_SrcBlend", (float)BlendMode.One);
                mat.SetFloat("_DstBlend", (float)BlendMode.One);
                mat.SetFloat("_SrcBlendAlpha", (float)BlendMode.One);
                mat.SetFloat("_DstBlendAlpha", (float)BlendMode.One);
            }
            else
            {
                mat.SetFloat("_Blend", 0f);
                mat.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
                mat.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
                mat.SetFloat("_SrcBlendAlpha", (float)BlendMode.One);
                mat.SetFloat("_DstBlendAlpha", (float)BlendMode.OneMinusSrcAlpha);
            }

            EditorUtility.SetDirty(mat);
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
        }
    }
}
