using System.Collections.Generic;
using UnityEngine;

namespace Stateless.EditorTools
{
    /// <summary>
    /// T33 dressing pass: practical lights, pipe runs, cable trays, floor props and hazard stripes for every chamber.
    /// Deterministic (seeded by chamber index). Chamber builders call Apply(root, index) as their last step.
    /// Everything lands under a "Dressing" group; wall-mounted props have no collider, floor props do (Environment).
    /// </summary>
    public static class ChamberDressing
    {
        // index -> depth, half width of the interior (inner wall face), north inner z
        static readonly float[] Depths = { 10f, 12f, 12f, 12f, 16f, 6f };

        struct Rect
        {
            public float x0, z0, x1, z1;
            public Rect(float ax, float az, float bx, float bz) { x0 = Mathf.Min(ax, bx); x1 = Mathf.Max(ax, bx); z0 = Mathf.Min(az, bz); z1 = Mathf.Max(az, bz); }
            public Rect Grow(float m) { return new Rect(x0 - m, z0 - m, x1 + m, z1 + m); }
            public bool Overlaps(Rect o) { return x0 < o.x1 && o.x0 < x1 && z0 < o.z1 && o.z0 < z1; }
            public Vector2 Centre { get { return new Vector2((x0 + x1) * 0.5f, (z0 + z1) * 0.5f); } }
        }

        static readonly HashSet<string> StructureGroups = new HashSet<string> { "Divider", "Cage", "Interior", "Wall_End" };

        public static void Apply(GameObject rootGo, int index)
        {
            var root = rootGo.transform;
            var old = root.Find("Dressing");
            if (old != null) Object.DestroyImmediate(old.gameObject);

            float depth = Depths[index];
            bool corridor = index == 5;
            float halfW = corridor ? 1.75f : 5.75f;
            float northInner = -depth + 0.25f;
            var rng = new System.Random(1000 + index * 97);

            var dress = new GameObject("Dressing").transform;
            dress.SetParent(root, false);
            Transform Group(string n) { var g = new GameObject(n).transform; g.SetParent(dress, false); return g; }

            // ---- keep-out analysis ----------------------------------------------------------------
            var puzzle = new List<Rect>();      // 1.5 m clearance (per-name overrides below)
            var structure = new List<Rect>();   // interior walls etc.
            var puzzleObjs = new Dictionary<string, Rect>();
            Collect(root, puzzle, structure, puzzleObjs);

            var keep = new List<Rect>();
            keep.AddRange(puzzle);
            foreach (var s in structure) keep.Add(s.Grow(0.35f));
            if (!corridor) keep.Add(new Rect(-2.8f, northInner - 0.5f, 2.8f, northInner + 1.9f)); // door approach
            keep.Add(new Rect(-2.5f, -2.0f, 2.5f, -0.2f)); // checkpoint / spawn area (north half of chamber start)

            // ---- wall lights (Point light per prefab, 2.2) ---------------------------------------
            var lights = Group("WallLights");
            float Jit(float a) { return ((float)rng.NextDouble() * 2f - 1f) * a; }
            if (corridor)
            {
                // End-wall pair (T27 deferred) above the WING B sign, plus one on each corridor wall.
                WingAKit.Place("WallLight", lights, new Vector3(0.85f, 3.15f, northInner), 0f, "WallLight_End_E");
                WingAKit.Place("WallLight", lights, new Vector3(-0.85f, 3.15f, northInner), 0f, "WallLight_End_W");
                WingAKit.Place("WallLight", lights, new Vector3(halfW, 3.0f, -3f + Jit(0.3f)), -90f, "WallLight_E_0");
                WingAKit.Place("WallLight", lights, new Vector3(-halfW, 3.0f, -3f + Jit(0.3f)), 90f, "WallLight_W_0");
            }
            else
            {
                WingAKit.Place("WallLight", lights, new Vector3(3.4f + Jit(0.5f), 3.0f, northInner), 0f, "WallLight_N_E");
                WingAKit.Place("WallLight", lights, new Vector3(-3.4f + Jit(0.5f), 3.0f, northInner), 0f, "WallLight_N_W");
                for (int k = 0; k < 2; k++)
                {
                    float z = -depth * (k == 0 ? 0.30f : 0.70f) + Jit(0.6f);
                    WingAKit.Place("WallLight", lights, new Vector3(halfW, 3.0f, z), -90f, "WallLight_E_" + k);
                    WingAKit.Place("WallLight", lights, new Vector3(-halfW, 3.0f, z + Jit(1.0f)), 90f, "WallLight_W_" + k);
                }
                if (index == 0)
                {
                    WingAKit.Place("WallLight", lights, new Vector3(3.4f, 3.0f, -0.25f), 180f, "WallLight_S_E");
                    WingAKit.Place("WallLight", lights, new Vector3(-3.4f, 3.0f, -0.25f), 180f, "WallLight_S_W");
                }
            }

            // ---- pipe runs (one side) and cable tray (opposite side) ------------------------------
            int pipeSide = (index % 2 == 0) ? 1 : -1;
            float pipeYaw = pipeSide > 0 ? -90f : 90f;
            int segs = Mathf.RoundToInt(depth / 2f);
            var pipes = Group("Pipes");
            foreach (float y in new[] { 3.35f, 3.68f })
            {
                for (int i = 0; i < segs; i++)
                {
                    float zc = -1f - 2f * i;
                    // Pipe 2m runs along local X; yaw 90 turns X into -Z.
                    WingAKit.Place("Pipe_2m", pipes, new Vector3(pipeSide * (halfW - 0.13f), y, zc), 90f, $"Pipe_{y:0.00}_{i}");
                }
                for (int i = 0; i <= segs; i++)
                {
                    if (i == 0 || i == segs) { if (rng.NextDouble() < 0.5) continue; }
                    WingAKit.Place("Pipe_Bracket", pipes, new Vector3(pipeSide * halfW, y, -2f * i + (i == 0 ? -0.15f : i == segs ? 0.15f : 0f)), pipeYaw, $"Bracket_{y:0.00}_{i}");
                }
            }
            // tray run
            {
                // Wall-mounted tray run on the opposite side; random gap keeps it from reading as a strict grid.
                var trays = Group("CableTrays");
                int skip = rng.Next(0, segs);
                for (int i = 0; i < segs; i++)
                {
                    if (i == skip && segs > 3) continue;
                    WingAKit.Place("CableTray_2m", trays, new Vector3(-pipeSide * (halfW - 0.17f), 2.45f + Jit(0.0f), -1f - 2f * i), 90f, "Tray_" + i);
                }
            }

            // ---- floor props against walls -----------------------------------------------------------
            var propsG = Group("FloorProps");
            var placed = new List<Rect>();
            var placedCentres = new List<Vector2>();
            string[] order = corridor
                ? new[] { "Console", "Canister", "Canister" }
                : new[] { "Console", "Canister", "Locker", "Console", "Canister", "Locker", "Barrier" };
            // Rotate the pattern per chamber so the sequence differs, and shuffle which wall each prop prefers.
            int rot = rng.Next(order.Length);
            int want = corridor ? 3 : 5;
            int[] wallPref = { rng.Next(0, 2), 2, rng.Next(0, 2), rng.Next(0, 2), 2 };
            var sizes = new Dictionary<string, Vector2>
            {
                { "Console", new Vector2(1.2f, 0.6f) }, { "Canister", new Vector2(0.5f, 0.5f) },
                { "Locker", new Vector2(0.8f, 0.5f) }, { "Barrier", new Vector2(1.5f, 0.1f) },
            };
            int sideFlip = rng.Next(0, 2);
            for (int n = 0, tries = 0; n < want && tries < want * 4; tries++)
            {
                string type = order[(n + rot) % order.Length];
                Vector2 sz = sizes[type];
                bool strict = tries < want * 2; // second half of the attempts drops the preferences
                bool southHalf = (n % 3 != 2);
                bool found = false; float bestScore = -1f; Vector3 bestPos = Vector3.zero; float bestYaw = 0f; Rect bestRect = default;
                for (int c = 0; c < 120; c++)
                {
                    int wall = corridor ? rng.Next(0, 2) : (strict && rng.NextDouble() < 0.8 ? wallPref[n % wallPref.Length] : rng.Next(0, 3));
                    if (wall < 2 && sideFlip == 1 && strict && rng.NextDouble() < 0.5) wall = 1 - wall;
                    float w = sz.x, d = sz.y;
                    Vector3 pos; float yaw; Rect fp;
                    if (wall == 2)
                    {
                        float xr = halfW - 0.5f - w * 0.5f;
                        float x = (float)(rng.NextDouble() * 2 - 1) * xr;
                        pos = new Vector3(x, 0f, northInner + 0.08f + d * 0.5f); yaw = 0f;
                        fp = new Rect(x - w * 0.5f, pos.z - d * 0.5f, x + w * 0.5f, pos.z + d * 0.5f);
                    }
                    else
                    {
                        float zmin = -(depth - 0.7f - w * 0.5f), zmax = -(0.7f + w * 0.5f);
                        if (strict && !corridor) { if (southHalf) zmin = -depth * 0.5f; else zmax = -depth * 0.5f; }
                        if (zmax < zmin) continue;
                        float z = zmin + (float)rng.NextDouble() * (zmax - zmin);
                        float sx = wall == 0 ? 1f : -1f;
                        float x = sx * (halfW - 0.08f - d * 0.5f);
                        pos = new Vector3(x, 0f, z); yaw = wall == 0 ? -90f : 90f;
                        fp = new Rect(x - d * 0.5f, z - w * 0.5f, x + d * 0.5f, z + w * 0.5f);
                    }
                    if (type == "Locker" && pos.z > -depth * 0.45f && !corridor) continue; // tall props stay in the far half
                    bool ok = true;
                    foreach (var k in keep) if (fp.Overlaps(k)) { ok = false; break; }
                    if (!ok) continue;
                    foreach (var p in placed) if (fp.Overlaps(p.Grow(0.4f))) { ok = false; break; }
                    if (!ok) continue;
                    float minD = 99f;
                    foreach (var pc in placedCentres) minD = Mathf.Min(minD, Vector2.Distance(pc, fp.Centre));
                    float score = Mathf.Min(minD, 5f) * 0.5f + (float)rng.NextDouble() * 2f;
                    if (score > bestScore) { bestScore = score; found = true; bestPos = pos; bestYaw = yaw; bestRect = fp; }
                }
                if (!found) continue;
                WingAKit.Place(type, propsG, bestPos, bestYaw, $"{type}_{n}");
                placed.Add(bestRect); placedCentres.Add(bestRect.Centre);
                n++;
            }

            // ---- hazard stripes -------------------------------------------------------------------------
            var stripes = Group("HazardStripes");
            const float sy = 0.008f;
            int sn = 0;
            void Stripe(float x, float z, float yaw, float y = sy)
            {
                float hl = 1f, hw = 0.1f;
                Rect r = (Mathf.Abs(yaw) < 1f || Mathf.Abs(Mathf.Abs(yaw) - 180f) < 1f) ? new Rect(x - hl, z - hw, x + hl, z + hw) : new Rect(x - hw, z - hl, x + hw, z + hl);
                if (r.x0 < -halfW + 0.05f || r.x1 > halfW - 0.05f || r.z0 < -depth + 0.3f || r.z1 > -0.05f) return;
                foreach (var s in structure) if (r.Overlaps(s)) return;
                WingAKit.Place("HazardStripe_2m", stripes, new Vector3(x, y, z), yaw, "Stripe_" + (sn++));
            }
            if (!corridor)
            {
                // Two bars flanking the door line (cables run through the gap in the middle).
                float zs = northInner + 1.65f;
                Stripe(-1.7f, zs, 0f); Stripe(1.7f, zs, 0f);
            }
            else
            {
                // Corridor edge lines.
                for (int i = 0; i < 3; i++) { Stripe(1.3f, -1f - 2f * i, 90f); Stripe(-1.3f, -1f - 2f * i, 90f); }
            }
            foreach (var kv in puzzleObjs)
            {
                if (!(kv.Key.StartsWith("Drain") || kv.Key.StartsWith("Heater") || kv.Key.StartsWith("Wire"))) continue;
                Rect r = kv.Value; float off = 0.14f;
                bool longZ = (r.z1 - r.z0) >= (r.x1 - r.x0);
                // long edges
                foreach (float sgn in new[] { -1f, 1f })
                    if (longZ) TileZ(sgn < 0 ? r.x0 - off : r.x1 + off, r.z0, r.z1);
                    else TileX(sgn < 0 ? r.z0 - off : r.z1 + off, r.x0, r.x1);
                // short edges
                foreach (float sgn in new[] { -1f, 1f })
                    if (longZ) TileX(sgn < 0 ? r.z0 - off : r.z1 + off, r.x0, r.x1);
                    else TileZ(sgn < 0 ? r.x0 - off : r.x1 + off, r.z0, r.z1);
            }
            void TileX(float z, float xa, float xb)
            {
                int cnt = Mathf.Max(1, Mathf.RoundToInt((xb - xa) / 2f));
                float start = (xa + xb) * 0.5f - cnt;
                for (int i = 0; i < cnt; i++) Stripe(start + 1f + 2f * i, z, 0f, sy + 0.0005f * (i % 2));
            }
            void TileZ(float x, float za, float zb)
            {
                int cnt = Mathf.Max(1, Mathf.RoundToInt((zb - za) / 2f));
                float start = (za + zb) * 0.5f - cnt;
                for (int i = 0; i < cnt; i++) Stripe(x, start + 1f + 2f * i, 90f, sy + 0.0005f * (i % 2));
            }

            Debug.Log($"[ChamberDressing] chamber {index + 1}: {lights.childCount} lights, {propsG.childCount} floor props, {stripes.childCount} stripes");
        }

        // ---- helpers ---------------------------------------------------------------------------------------

        static Rect BoxRect(BoxCollider bc)
        {
            var t = bc.transform; var c = bc.center; var h = bc.size * 0.5f;
            float x0 = 1e9f, z0 = 1e9f, x1 = -1e9f, z1 = -1e9f;
            for (int i = 0; i < 8; i++)
            {
                var p = t.TransformPoint(c + new Vector3((i & 1) == 0 ? -h.x : h.x, (i & 2) == 0 ? -h.y : h.y, (i & 4) == 0 ? -h.z : h.z));
                x0 = Mathf.Min(x0, p.x); x1 = Mathf.Max(x1, p.x); z0 = Mathf.Min(z0, p.z); z1 = Mathf.Max(z1, p.z);
            }
            return new Rect(x0, z0, x1, z1);
        }

        static Rect MeshRect(MeshRenderer mr)
        {
            var mf = mr.GetComponent<MeshFilter>();
            var b = mf.sharedMesh.bounds; var t = mr.transform;
            float x0 = 1e9f, z0 = 1e9f, x1 = -1e9f, z1 = -1e9f;
            for (int i = 0; i < 8; i++)
            {
                var p = t.TransformPoint(b.center + new Vector3((i & 1) == 0 ? -b.extents.x : b.extents.x, (i & 2) == 0 ? -b.extents.y : b.extents.y, (i & 4) == 0 ? -b.extents.z : b.extents.z));
                x0 = Mathf.Min(x0, p.x); x1 = Mathf.Max(x1, p.x); z0 = Mathf.Min(z0, p.z); z1 = Mathf.Max(z1, p.z);
            }
            return new Rect(x0, z0, x1, z1);
        }

        static void Collect(Transform root, List<Rect> puzzle, List<Rect> structure, Dictionary<string, Rect> named)
        {
            foreach (Transform top in root)
            {
                string n = top.name;
                if (n == "Shell" || n == "Dressing") continue;
                bool isStructure = StructureGroups.Contains(n);
                var rects = new List<Rect>();
                foreach (var bc in top.GetComponentsInChildren<BoxCollider>(false)) rects.Add(BoxRect(bc));
                foreach (var mr in top.GetComponentsInChildren<MeshRenderer>(false))
                    if (mr.GetComponent<MeshFilter>() != null && mr.GetComponent<MeshFilter>().sharedMesh != null) rects.Add(MeshRect(mr));
                if (rects.Count == 0) continue;
                // Union rect for named hazards (collider only, if present).
                Rect u = rects[0];
                foreach (var r in rects) u = new Rect(Mathf.Min(u.x0, r.x0), Mathf.Min(u.z0, r.z0), Mathf.Max(u.x1, r.x1), Mathf.Max(u.z1, r.z1));
                if (isStructure) { structure.AddRange(rects); continue; }
                float margin = 1.5f;
                if (n.StartsWith("Sign")) margin = 0.6f;
                else if (n == "Checkpoint") margin = 0.4f;
                else if (n == "LevelExit") margin = 0.1f;
                foreach (var r in rects) puzzle.Add(r.Grow(margin));
                var bcs = top.GetComponent<BoxCollider>();
                named[n] = bcs != null ? BoxRect(bcs) : u;
            }
        }
    }
}
