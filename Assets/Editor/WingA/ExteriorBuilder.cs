using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace Stateless.EditorTools
{
    /// <summary>
    /// E1: cheap exterior dressing around Wing A so the frame reads as a facility instead of floating rooms in a black void.
    /// Builds Assets/Prefabs/Systems/WingExterior.prefab (instanced by WingASceneBuilder): a dark panelled deck under the wing,
    /// machinery blocks and a catwalk beyond the chamber walls, two tall outer bulkheads and an end wall.
    /// Everything is Unlit, collider-free, on the Default layer (so it can never occlude gameplay or the occluder fade, which only
    /// casts against Environment) and in the #0C1016 family: nearer pieces are a little lighter and each tier steps darker towards the
    /// fog colour, with a vertical gradient on the bulkheads, so the rooms stay the brightest thing in frame.
    /// Order: MaterialLibraryBuilder.Build, VfxTextureBuilder.Build, ... LightingBuilder.BuildAll, ExteriorBuilder.Build, WingASceneBuilder.Build.
    /// </summary>
    public static class ExteriorBuilder
    {
        public const string PrefabPath = "Assets/Prefabs/Systems/WingExterior.prefab";
        const string TexDir = "Assets/Art/Textures/";
        const string MatDir = "Assets/Art/Materials/";

        // The wing: chambers span z 0 .. -68 (C6 ends at -68), x -6 .. 6.
        const float ZNorth = -68f;
        const float WallX = 13.5f;

        static Color Hex(string h) { ColorUtility.TryParseHtmlString(h, out var c); return c; }

        [MenuItem("Stateless/Build/Exterior")]
        public static void Build()
        {
            Directory.CreateDirectory(Path.GetDirectoryName(PrefabPath));
            var deckTex = WriteDeckTexture();
            var gradTex = WriteWallGradient();

            // Tier materials (0 nearest/lightest ... 3 = fog colour). Colours stay in the #0C1016 family.
            var shell = new[] { Mat("M_Ext_Shell0", "#18212C", null), Mat("M_Ext_Shell1", "#131A24", null), Mat("M_Ext_Shell2", "#0F151D", null), Mat("M_Ext_Shell3", "#0D1218", null) };
            var trim = new[] { Mat("M_Ext_Trim0", "#212C39", null), Mat("M_Ext_Trim1", "#1B2431", null), Mat("M_Ext_Trim2", "#18212C", null), Mat("M_Ext_Trim3", "#121A23", null) };
            var wallMat = Mat("M_Ext_Bulkhead", "#1D2733", gradTex);
            var deckMat = Mat("M_Ext_Deck", "#FFFFFF", deckTex);
            var slitAmber = Mat("M_Ext_SlitAmber", "#3F301C", null);
            var slitCyan = Mat("M_Ext_SlitCyan", "#193A4C", null);

            var root = new GameObject("WingExterior");
            var rng = new System.Random(4242);
            float R(float a, float b) { return a + (float)rng.NextDouble() * (b - a); }

            // ---- deck: panelled floor under the whole wing and the area beyond, sitting just above the void plane (y -0.6) ----
            var deck = GameObject.CreatePrimitive(PrimitiveType.Quad);
            deck.name = "Deck";
            Setup(deck, root.transform, deckMat);
            deck.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
            deck.transform.localScale = new Vector3(DeckW, DeckL, 1f);
            deck.transform.position = new Vector3(0f, -0.52f, DeckZ0 - DeckL * 0.5f);

            // ---- outer bulkheads (tall, gradient, ribbed) ----
            var walls = new GameObject("Bulkheads").transform; walls.SetParent(root.transform, false);
            float zS = 8f, zN = -80f, len = zS - zN, zc = (zS + zN) * 0.5f;
            const float H = 14f, y0 = -0.6f;
            foreach (int side in new[] { -1, 1 })
            {
                Box("Bulkhead_" + (side < 0 ? "W" : "E"), walls, new Vector3(side * WallX, y0 + H * 0.5f, zc), new Vector3(0.6f, H, len), wallMat);
                for (float z = zS - 2f; z > zN; z -= 4f)
                    Box("Rib", walls, new Vector3(side * (WallX - 0.5f), y0 + H * 0.5f, z), new Vector3(0.5f, H, 0.45f), trim[2]);
                foreach (float by in new[] { 2.2f, 6.0f, 9.8f })
                    Box("Band", walls, new Vector3(side * (WallX - 0.3f), by, zc), new Vector3(0.3f, 0.32f, len), trim[2]);
                for (float z = zS - 4f, i = 0; z > zN + 2f; z -= 4f, i++)
                    Box("Slit", walls, new Vector3(side * (WallX - 0.34f), 4.1f, z), new Vector3(0.1f, 0.2f, 2.2f), ((int)i % 3 == 1) ? slitAmber : slitCyan);
            }
            // end wall beyond the exit corridor (and one far behind the start, never seen from the camera but keeps the box closed)
            foreach (float ez in new[] { zN, zS })
            {
                Box("EndWall", walls, new Vector3(0f, y0 + H * 0.5f, ez), new Vector3(WallX * 2f, H, 0.6f), wallMat);
                for (float x = -WallX + 3f; x < WallX - 1f; x += 4f)
                    Box("EndRib", walls, new Vector3(x, y0 + H * 0.5f, ez + (ez < 0 ? 0.5f : -0.5f)), new Vector3(0.45f, H, 0.5f), trim[2]);
                foreach (float by in new[] { 2.2f, 6.0f, 9.8f })
                    Box("EndBand", walls, new Vector3(0f, by, ez + (ez < 0 ? 0.3f : -0.3f)), new Vector3(WallX * 2f, 0.32f, 0.3f), trim[2]);
            }

            // ---- machinery blocks on the deck, beyond the chamber walls ----
            var blocks = new GameObject("Blocks").transform; blocks.SetParent(root.transform, false);
            foreach (int side in new[] { -1, 1 })
            {
                for (int row = 0; row < 3; row++)
                {
                    float z = zS - R(0f, 3f);
                    while (z > zN + 4f)
                    {
                        float d = R(3f, 6.5f);
                        float w = R(2f, 4.5f);
                        float xIn = 7.7f + row * 1.6f + R(0f, 1.4f);
                        float h = row == 0 ? R(1.2f, 3.2f) : R(2.2f, 5.5f + row * 1.5f);
                        float gap = R(0.8f, 3.2f);
                        if (rng.NextDouble() < 0.82f && xIn + w < WallX - 1f)
                        {
                            float cx = side * (xIn + w * 0.5f);
                            int tier = Mathf.Clamp(Mathf.FloorToInt((xIn - 7f) / 2.0f), 0, 3);
                            Box("Block", blocks, new Vector3(cx, -0.52f + h * 0.5f, z - d * 0.5f), new Vector3(w, h, d), shell[tier]);
                            Box("BlockTop", blocks, new Vector3(cx, -0.52f + h + 0.07f, z - d * 0.5f), new Vector3(w + 0.2f, 0.14f, d + 0.2f), trim[tier]);
                            Box("BlockBand", blocks, new Vector3(cx, -0.52f + h * 0.45f, z - d * 0.5f), new Vector3(w + 0.1f, 0.12f, d + 0.1f), trim[Mathf.Min(3, tier + 1)]);
                            if (row == 0 && rng.NextDouble() < 0.5)
                                Box("BlockSlit", blocks, new Vector3(side * (xIn - 0.02f), -0.52f + h * 0.7f, z - d * 0.5f), new Vector3(0.06f, 0.16f, Mathf.Min(d * 0.7f, 2.4f)), rng.NextDouble() < 0.5 ? slitAmber : slitCyan);
                        }
                        z -= d + gap;
                    }
                }
            }

            // ---- catwalk and pipes hugging the outside of the chamber walls ----
            var cat = new GameObject("Catwalk").transform; cat.SetParent(root.transform, false);
            const float catY = 3.45f;
            foreach (int side in new[] { -1, 1 })
            {
                for (float z = zS - 1f; z > zN + 2f; z -= 9f)
                {
                    float segLen = 8f, zm = z - segLen * 0.5f;
                    Box("Platform", cat, new Vector3(side * 8.1f, catY, zm), new Vector3(2.0f, 0.14f, segLen), trim[0]);
                    Box("Rail", cat, new Vector3(side * 9.05f, catY + 1.0f, zm), new Vector3(0.07f, 0.07f, segLen), trim[0]);
                    Box("RailMid", cat, new Vector3(side * 9.05f, catY + 0.5f, zm), new Vector3(0.05f, 0.05f, segLen), trim[1]);
                    for (float pz = z; pz >= z - segLen - 0.01f; pz -= 2f)
                        Box("Post", cat, new Vector3(side * 9.05f, catY + 0.5f, pz), new Vector3(0.08f, 1.0f, 0.08f), trim[0]);
                    foreach (float lz in new[] { z - 0.5f, z - segLen + 0.5f })
                        Box("Leg", cat, new Vector3(side * 8.7f, (catY - 0.52f) * 0.5f - 0.26f, lz), new Vector3(0.28f, catY + 0.52f, 0.28f), trim[1]);
                }
                // two long pipes high on the bulkhead side of the deck
                foreach (float py in new[] { 5.2f, 5.7f })
                {
                    var pipe = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                    pipe.name = "Pipe";
                    Setup(pipe, cat, trim[1]);
                    pipe.transform.position = new Vector3(side * (WallX - 1.3f), py, zc);
                    pipe.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
                    pipe.transform.localScale = new Vector3(0.34f, len * 0.5f, 0.34f);
                }
            }

            // ---- dim cross gantries high up between the bulkheads (read as depth, sit above the camera so they never block the view) ----
            var gantry = new GameObject("Gantries").transform; gantry.SetParent(root.transform, false);
            for (float z = zS - 6f; z > zN + 4f; z -= 11f)
            {
                Box("GantryBeam", gantry, new Vector3(0f, 12.4f, z), new Vector3(WallX * 2f, 0.5f, 0.5f), trim[3]);
                Box("GantryBeamLow", gantry, new Vector3(0f, 11.7f, z), new Vector3(WallX * 2f, 0.3f, 0.3f), trim[3]);
            }

            PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
            int count = root.GetComponentsInChildren<MeshRenderer>().Length;
            Object.DestroyImmediate(root);
            AssetDatabase.SaveAssets();
            Debug.Log("[ExteriorBuilder] built " + PrefabPath + " (" + count + " renderers)");
        }

        // ---------------------------------------------------------------- helpers
        const float DeckW = 60f, DeckL = 100f, DeckZ0 = 14f;

        static void Setup(GameObject go, Transform parent, Material m)
        {
            var col = go.GetComponent<Collider>();
            if (col != null) Object.DestroyImmediate(col);
            go.transform.SetParent(parent, false);
            go.layer = 0;
            var mr = go.GetComponent<MeshRenderer>();
            mr.sharedMaterial = m;
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows = false;
            mr.lightProbeUsage = LightProbeUsage.Off;
            mr.reflectionProbeUsage = ReflectionProbeUsage.Off;
            GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.BatchingStatic);
        }

        static GameObject Box(string name, Transform parent, Vector3 pos, Vector3 size, Material m)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            Setup(go, parent, m);
            go.transform.position = pos;
            go.transform.localScale = size;
            return go;
        }

        static Material Mat(string name, string hex, Texture2D tex)
        {
            string path = MatDir + name + ".mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null)
            {
                m = new Material(Shader.Find("Universal Render Pipeline/Unlit"));
                AssetDatabase.CreateAsset(m, path);
            }
            m.shader = Shader.Find("Universal Render Pipeline/Unlit");
            m.SetColor("_BaseColor", Hex(hex));
            m.SetTexture("_BaseMap", tex);
            m.SetFloat("_Surface", 0f);
            EditorUtility.SetDirty(m);
            return m;
        }

        static Texture2D SaveTex(string name, Texture2D t, bool mips)
        {
            string path = TexDir + name + ".png";
            File.WriteAllBytes(path, t.EncodeToPNG());
            Object.DestroyImmediate(t);
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
            var imp = (TextureImporter)AssetImporter.GetAtPath(path);
            imp.mipmapEnabled = mips;
            imp.wrapMode = TextureWrapMode.Clamp;
            imp.filterMode = FilterMode.Bilinear;
            imp.anisoLevel = 4;
            imp.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        /// <summary>Deck texture: dark panel grid (2 m panels, darker seams, a few lighter panels), darkening with distance from the wing axis and towards the ends.</summary>
        static Texture2D WriteDeckTexture()
        {
            const int W = 512, Hh = 1024;
            var t = new Texture2D(W, Hh, TextureFormat.RGBA32, false);
            var px = new Color32[W * Hh];
            var rng = new System.Random(77);
            var panelTone = new float[(int)(DeckW / 2f) + 2, (int)(DeckL / 2f) + 2];
            for (int i = 0; i < panelTone.GetLength(0); i++)
                for (int j = 0; j < panelTone.GetLength(1); j++) panelTone[i, j] = 0.85f + (float)rng.NextDouble() * 0.3f;
            var near = Hex("#1D2733"); var far = Hex("#0C1016");
            for (int y = 0; y < Hh; y++)
                for (int x = 0; x < W; x++)
                {
                    float wx = (x + 0.5f) / W * DeckW - DeckW * 0.5f;                   // world x
                    // Quad rotated 90 degrees about X: local +y (v = 1) maps to world +z, so texture row 0 is the north (-z) end.
                    float wz = (DeckZ0 - DeckL) + (y + 0.5f) / Hh * DeckL;
                    float lat = Mathf.Clamp01((Mathf.Abs(wx) - 6f) / 20f);               // 0 beside the wing, 1 far out
                    float ends = Mathf.Clamp01(Mathf.Max(wz - 6f, -72f - wz) / 18f);
                    float k = Mathf.Clamp01(Mathf.Max(lat, ends));
                    k = Mathf.SmoothStep(0f, 1f, k);
                    int pi = (int)((wx + DeckW * 0.5f) / 2f), pj = (int)((DeckZ0 - wz) / 2f);
                    float tone = panelTone[pi, pj];
                    float fx = Mathf.Repeat(wx + DeckW * 0.5f, 2f), fz = Mathf.Repeat(DeckZ0 - wz, 2f);
                    float seam = (fx < 0.07f || fx > 1.93f || fz < 0.07f || fz > 1.93f) ? 0.55f : 1f;
                    var c = Color.Lerp(near, far, k) * tone * seam;
                    c.a = 1f;
                    px[y * W + x] = c;
                }
            t.SetPixels32(px);
            return SaveTex("T_ExteriorDeck", t, true);
        }

        /// <summary>Vertical gradient for the outer bulkheads: dark at the bottom (down into the fog), a little lighter higher up.</summary>
        static Texture2D WriteWallGradient()
        {
            const int Hh = 128;
            var t = new Texture2D(4, Hh, TextureFormat.RGBA32, false);
            for (int y = 0; y < Hh; y++)
            {
                float v = y / (Hh - 1f);
                float g = Mathf.Lerp(0.38f, 1.0f, Mathf.SmoothStep(0f, 1f, v));
                for (int x = 0; x < 4; x++) t.SetPixel(x, y, new Color(g, g, g, 1f));
            }
            t.Apply();
            return SaveTex("T_ExteriorGradient", t, false);
        }
    }
}
