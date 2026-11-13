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
            AssetDatabase.Refresh();

            // Material name, texture name, additive
            BuildMaterial("M_Particle_Soft", "T_SoftCircle", false);
            BuildMaterial("M_Particle_Ring", "T_Ring", false);
            BuildMaterial("M_Particle_Streak", "T_Streak", true);
            BuildMaterial("M_Particle_Spark", "T_Spark", true);

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            return 4;
        }

        // ---- Textures -------------------------------------------------------------------

        // Normalised coordinates: u, v in [-1, 1], r = distance from centre (1 at the edge midpoint).
        static void WritePng(string name, System.Func<float, float, float, float> alphaFn)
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
            float along = 1f - SmoothStep(0.7f, 1.0f, Mathf.Abs(v));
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

        static void BuildMaterial(string matName, string texName, bool additive)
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
            mat.SetColor("_BaseColor", Color.white);
            if (mat.HasProperty("_Color")) mat.SetColor("_Color", Color.white);

            mat.SetFloat("_Surface", 1f);
            mat.SetFloat("_ZWrite", 0f);
            mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            mat.SetOverrideTag("RenderType", "Transparent");
            mat.renderQueue = (int)RenderQueue.Transparent;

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
