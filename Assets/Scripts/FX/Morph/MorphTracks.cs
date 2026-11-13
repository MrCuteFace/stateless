using System.Collections.Generic;
using UnityEngine;
using Stateless.Player;

namespace Stateless.FX
{
    /// <summary>
    /// The six morph tracks plus Death and Reform (CHARACTER_PLAN 3.1-3.6, 3.8) as static key tables.
    /// <see cref="Evaluate"/> is a pure function of (id, u, accent): no state, no randomness, no time.
    /// Key convention: an ease on a key (EO / EI / SS) shapes the segment that ARRIVES at that key.
    /// Before a channel's first key it holds the rest value of the form the track leaves; after its last key it holds that key.
    /// </summary>
    public static class MorphTracks
    {
        public const float DurationMs = 300f;

        public static float Duration(MorphId id) =>
            id == MorphId.Death ? 0.25f : id == MorphId.Reform ? 0.35f : DurationMs / 1000f;

        public static MorphId IdFor(MatterState from, MatterState to)
        {
            if (from == to) return MorphId.None;
            switch (from)
            {
                case MatterState.Solid: return to == MatterState.Liquid ? MorphId.SolidToLiquid : MorphId.SolidToGas;
                case MatterState.Liquid: return to == MatterState.Solid ? MorphId.LiquidToSolid : MorphId.LiquidToGas;
                default: return to == MatterState.Solid ? MorphId.GasToSolid : MorphId.GasToLiquid;
            }
        }

        public static MatterState FromOf(MorphId id)
        {
            switch (id)
            {
                case MorphId.SolidToLiquid: case MorphId.SolidToGas: return MatterState.Solid;
                case MorphId.LiquidToSolid: case MorphId.LiquidToGas: return MatterState.Liquid;
                case MorphId.GasToSolid: case MorphId.GasToLiquid: return MatterState.Gas;
                default: return MatterState.Solid;
            }
        }

        public static MatterState ToOf(MorphId id)
        {
            switch (id)
            {
                case MorphId.SolidToLiquid: case MorphId.GasToLiquid: return MatterState.Liquid;
                case MorphId.SolidToGas: case MorphId.LiquidToGas: return MatterState.Gas;
                default: return MatterState.Solid;
            }
        }

        // ------------------------------------------------------------------ colours
        static readonly Color Cyan = new Color(0.145f, 0.784f, 0.949f);     // #25C8F2
        static readonly Color Orange = new Color(1f, 0.608f, 0.184f);       // #FF9B2F
        static readonly Color Violet = new Color(0.714f, 0.549f, 1f);       // #B68CFF
        static readonly Color PaleViolet = new Color(0.914f, 0.863f, 1f);   // #E9DCFF
        static readonly Color PaleViolet2 = new Color(0.929f, 0.902f, 1f);  // #EDE6FF
        static readonly Color Frost = new Color(0.624f, 0.91f, 1f);         // #9FE8FF

        // ------------------------------------------------------------------ rest poses
        public static Vector3 UnitOf(MatterState s) =>
            s == MatterState.Solid ? new Vector3(1, 0, 0) : s == MatterState.Liquid ? new Vector3(0, 1, 0) : new Vector3(0, 0, 1);

        public static float EyeSizeOf(MatterState s) => s == MatterState.Solid ? 1f : 1.25f;

        static RobotPose RobotRest(bool present) => new RobotPose
        {
            presence = present ? 1f : 0f, dissolve = present ? 0f : 1f, axis = 0f, sag = 0f, puff = 0f, tintAmount = 0f,
            edgeWidth = 0.10f, scale = Vector3.one, tint = Color.clear, edge = Color.black,
        };

        static BlobPose BlobRest(bool present) => new BlobPose
        {
            presence = present ? 1f : 0f, alpha = present ? 1f : 0f, lift = 0f, boil = 0f, evap = 0f, tintAmount = 0f,
            scale = present ? Vector3.one : Vector3.one * 0.3f, tint = Color.clear,
        };

        static CloudPose CloudRest(bool present) => new CloudPose
        {
            presence = present ? 1f : 0f, density = present ? 1f : 0f, radius = present ? 1f : 0.3f, lift = 0f, swirl = 1f,
            core = present ? 1f : 0f, tintAmount = 0f, tint = Color.clear,
        };

        public static MorphFrame Rest(MatterState s)
        {
            var f = new MorphFrame();
            f.robot = RobotRest(s == MatterState.Solid);
            f.blob = BlobRest(s == MatterState.Liquid);
            f.cloud = CloudRest(s == MatterState.Gas);
            f.eyes = new EyesPose { w = UnitOf(s), open = 1f, size = EyeSizeOf(s), glow = 1f };
            return f;
        }

        /// <summary>Every form absent, eyes invisible (used while dead).</summary>
        public static MorphFrame Hidden()
        {
            var f = new MorphFrame();
            f.robot = RobotRest(false); f.blob = BlobRest(false); f.cloud = CloudRest(false);
            f.eyes = new EyesPose { w = UnitOf(MatterState.Solid), open = 0f, size = 1f, glow = 0f };
            return f;
        }

        // ------------------------------------------------------------------ key tables
        enum E { L, EO, EI, SS }

        struct K { public float t, v; public E e; }

        static K k(float t, float v, E e = E.L) => new K { t = t, v = v, e = e };

        sealed class Ch
        {
            readonly K[] _k;
            public Ch(params K[] keys) { _k = keys; }

            public float Eval(float ms, float rest)
            {
                if (_k == null || _k.Length == 0 || ms < _k[0].t) return rest;
                int last = _k.Length - 1;
                if (ms >= _k[last].t) return _k[last].v;
                for (int i = 0; i < last; i++)
                {
                    if (ms >= _k[i + 1].t) continue;
                    float span = _k[i + 1].t - _k[i].t;
                    float f = span <= 0f ? 1f : (ms - _k[i].t) / span;
                    switch (_k[i + 1].e)
                    {
                        case E.EO: f = 1f - (1f - f) * (1f - f); break;
                        case E.EI: f = f * f; break;
                        case E.SS: f = f * f * (3f - 2f * f); break;
                    }
                    return Mathf.LerpUnclamped(_k[i].v, _k[i + 1].v, f);
                }
                return _k[last].v;
            }
        }

        sealed class V3
        {
            readonly Ch _x, _y, _z;
            public V3(params (float t, float x, float y, float z, E e)[] keys)
            {
                var xs = new K[keys.Length]; var ys = new K[keys.Length]; var zs = new K[keys.Length];
                for (int i = 0; i < keys.Length; i++)
                {
                    xs[i] = k(keys[i].t, keys[i].x, keys[i].e); ys[i] = k(keys[i].t, keys[i].y, keys[i].e); zs[i] = k(keys[i].t, keys[i].z, keys[i].e);
                }
                _x = new Ch(xs); _y = new Ch(ys); _z = new Ch(zs);
            }
            public Vector3 Eval(float ms, Vector3 rest) => new Vector3(_x.Eval(ms, rest.x), _y.Eval(ms, rest.y), _z.Eval(ms, rest.z));
        }

        static (float t, float x, float y, float z, E e) s3(float t, float x, float y, float z, E e = E.L) => (t, x, y, z, e);
        static (float t, float x, float y, float z, E e) u3(float t, float v, E e = E.L) => (t, v, v, v, e);

        sealed class Track
        {
            public MatterState from, to;
            // robot
            public Ch rDissolve, rSag, rPuff, rTintA, rEdgeW, rEdgeMix; public V3 rScale; public float rAxis; public Color rTint, rEdge, rEdge2; public float rEdgeMul = 4f;
            // blob
            public Ch bAlpha, bLift, bBoil, bEvap, bTintA; public V3 bScale; public Color bTint;
            // cloud
            public Ch cDensity, cRadius, cLift, cSwirl, cCore, cTintA; public Color cTint;
            // eyes: blend 0 = anchor of `from`, 1 = anchor of `to`
            public Ch eBlend, eOpen, eSize, eGlow;
            public MorphEvent[] events = new MorphEvent[0];
        }

        static MorphEvent Sfx(float ms, string id, float vol = 0f, bool always = false) =>
            new MorphEvent { timeMs = ms, kind = MorphEventKind.Sfx, id = id, a = vol, always = always };
        static MorphEvent Fov(float ms, float deg, bool always = false) =>
            new MorphEvent { timeMs = ms, kind = MorphEventKind.FovKick, a = deg, b = 0.25f, always = always };
        static MorphEvent Ring(float ms, float from, float to, int durMs) =>
            new MorphEvent { timeMs = ms, kind = MorphEventKind.Ring, a = from, b = to, count = durMs };
        static MorphEvent Burst(float ms, string id, int count) =>
            new MorphEvent { timeMs = ms, kind = MorphEventKind.Burst, id = id, count = count };
        static MorphEvent Clip(float ms, string state, float fade = 0.04f, float start = 0f) =>
            new MorphEvent { timeMs = ms, kind = MorphEventKind.Clip, id = state, a = fade, b = start };

        static readonly Dictionary<MorphId, Track> _tracks = Build();

        static Dictionary<MorphId, Track> Build()
        {
            var d = new Dictionary<MorphId, Track>();

            // 3.1 Solid -> Liquid, "Melt"
            d[MorphId.SolidToLiquid] = new Track
            {
                from = MatterState.Solid, to = MatterState.Liquid,
                rDissolve = new Ch(k(60, 0), k(240, 1)), rAxis = -1f, rSag = new Ch(k(60, 0), k(220, 1, E.EI)),
                rTintA = new Ch(k(0, 0), k(50, 0.4f), k(240, 1)), rTint = Cyan, rEdge = Cyan, rEdgeMul = 4f, rEdgeW = new Ch(k(0, 0.10f)),
                rScale = new V3(u3(0, 1), s3(50, 1.14f, 0.84f, 1.14f), s3(120, 1.20f, 0.70f, 1.20f), s3(220, 1.30f, 0.50f, 1.30f)),
                // C09: splat key 200 -> 180 ms (-20, within +-40): the ring and the splat drops now land in cell 7 instead of cell 8.
                bAlpha = new Ch(k(60, 0), k(140, 0.8f), k(180, 1)),
                bScale = new V3(s3(60, 0.45f, 0.20f, 0.45f), s3(180, 1.28f, 0.62f, 1.28f), s3(250, 0.92f, 1.12f, 0.92f), u3(300, 1)),
                eBlend = new Ch(k(60, 0), k(220, 1, E.EI)),
                eOpen = new Ch(k(0, 1), k(50, 0.25f), k(120, 0.4f), k(230, 1.3f), k(300, 1)),
                eSize = new Ch(k(60, 1), k(220, 1.25f)),
                events = new[]
                {
                    Sfx(0, "shift_liquid", 0, true), Fov(0, 1.5f, true), Clip(0, "Morph_Melt"),
                    Burst(60, "Droplets", 10), Sfx(180, "morph_splat"), Ring(180, 0.4f, 1.8f, 250), Burst(180, "SplatDrops", 14),   // C09: splat beat 200 -> 180 ms
                },
            };

            // 3.2 Solid -> Gas, "Sublimate"
            d[MorphId.SolidToGas] = new Track
            {
                from = MatterState.Solid, to = MatterState.Gas,
                rDissolve = new Ch(k(50, 0), k(220, 1)), rAxis = 1f, rPuff = new Ch(k(50, 0), k(230, 1, E.EO)),
                rTintA = new Ch(k(0, 0), k(60, 0.5f), k(240, 1)), rTint = Violet, rEdge = PaleViolet,
                // C07: edge x1.5 / width 0.08 (spec: x4 / 0.12) -- at x4 the pale-violet edge tone-mapped to a flat white sheet. Violet-white glow only.
                rEdgeMul = 1.5f, rEdgeW = new Ch(k(0, 0.08f)),
                // C07: y stretch capped at 1.06 then 1.0 (spec 1.12 / 1.20) and the dissolve ends at 220 ms, so the head never rises out of frame (<= ~0.2 m above start).
                rScale = new V3(u3(0, 1), s3(50, 0.90f, 1.06f, 0.90f), s3(230, 1.15f, 1.0f, 1.15f)),
                cDensity = new Ch(k(40, 0), k(220, 1, E.EO)), cRadius = new Ch(k(40, 0.45f), k(220, 1.18f), k(300, 1)),
                cLift = new Ch(k(40, 0.55f), k(300, 0)), cCore = new Ch(k(40, 2f), k(300, 1)),
                eBlend = new Ch(k(110, 0), k(280, 1, E.SS)),   // C19a E3: eyes start travelling at 110 ms (was 180) so they leave as the head dissolves
                eOpen = new Ch(k(0, 1), k(40, 1.3f), k(240, 1.3f), k(262, 0.1f), k(300, 1)),
                eSize = new Ch(k(110, 1), k(300, 1.25f)),
                events = new[]
                {
                    Sfx(0, "shift_gas", 0, true), Fov(0, 2.5f, true), Clip(0, "Morph_Puff"),
                    Burst(60, "Steam", 8), Burst(120, "Steam", 8), Burst(180, "Steam", 8),
                },
            };

            // 3.3 Liquid -> Solid, "Rise and set"
            d[MorphId.LiquidToSolid] = new Track
            {
                from = MatterState.Liquid, to = MatterState.Solid,
                bScale = new V3(u3(0, 1), s3(70, 0.62f, 1.90f, 0.62f, E.EO), s3(150, 0.55f, 2.60f, 0.55f), s3(260, 0.40f, 0.30f, 0.40f)),
                bAlpha = new Ch(k(150, 1), k(260, 0)),
                rDissolve = new Ch(k(70, 1), k(220, 0)), rAxis = -1f, rSag = new Ch(k(70, 0.35f), k(200, 0)),
                rTintA = new Ch(k(70, 0.8f), k(220, 0.15f), k(300, 0)), rTint = Cyan, rEdge = Cyan, rEdge2 = Orange,
                // C15 (lead review C09): edge x4 -> x2 and cyan for the first half (orange only from ~145 ms on), so the head no longer leaves a pale yellow-white scrap.
                rEdgeMix = new Ch(k(70, 0), k(110, 0), k(180, 1)), rEdgeMul = 2f, rEdgeW = new Ch(k(0, 0.08f)),
                rScale = new V3(s3(70, 0.85f, 1.15f, 0.85f), s3(240, 1.07f, 0.94f, 1.07f), u3(300, 1)),
                eBlend = new Ch(k(70, 0), k(200, 1, E.EO)),
                eOpen = new Ch(k(0, 1), k(200, 0.7f), k(215, 1.35f), k(300, 1)),
                eSize = new Ch(k(200, 1.25f), k(300, 1)),
                events = new[]
                {
                    Sfx(0, "morph_rise", 0, true), Clip(70, "Morph_Rise"),
                    Sfx(215, "shift_solid"), Fov(215, -2f), Burst(215, "Sparks", 12), Ring(215, 0.4f, 1.6f, 250),
                },
            };

            // 3.4 Liquid -> Gas, "Boil off"
            d[MorphId.LiquidToGas] = new Track
            {
                from = MatterState.Liquid, to = MatterState.Gas,
                bBoil = new Ch(k(0, 0), k(80, 1)),
                bScale = new V3(u3(0, 1), s3(80, 1.18f, 0.78f, 1.18f), s3(240, 0.55f, 0.35f, 0.55f)),
                bEvap = new Ch(k(80, 0), k(240, 1)), bAlpha = new Ch(k(80, 1), k(240, 0)),
                bTintA = new Ch(k(80, 0), k(240, 1)), bTint = Violet,
                cDensity = new Ch(k(80, 0), k(260, 1, E.EO)), cRadius = new Ch(k(80, 0.40f), k(240, 1.12f), k(300, 1)),
                cLift = new Ch(k(80, -0.28f), k(300, 0)), cCore = new Ch(k(80, 1.8f), k(300, 1)),
                eBlend = new Ch(k(100, 0), k(260, 1, E.EO)),
                eOpen = new Ch(k(0, 1), k(50, 1.3f), k(260, 1.3f), k(300, 1)),
                events = new[]
                {
                    Sfx(0, "shift_gas", 0, true), Fov(0, 2.5f, true),
                    Burst(20, "Bubbles", 4), Sfx(40, "hiss", 0.35f), Burst(60, "Bubbles", 4),
                    Burst(100, "Steam", 6), Burst(150, "Steam", 6), Burst(200, "Steam", 6),
                },
            };

            // 3.5 Gas -> Solid, "Condense and set"
            d[MorphId.GasToSolid] = new Track
            {
                from = MatterState.Gas, to = MatterState.Solid,
                // C15: the density ramp 1.35 -> 0 took 20 ms (200 -> 220), so cloud presence fell 1 -> 0 in ONE frame (a pop whenever a morph was interrupted late in G->S).
                // Now 1.35 holds to 160, reaches 1.0 at 175 and 0 at 250 (-40 / +30 ms, within +-40), i.e. presence falls at <= 0.22 per 60 fps frame. Core likewise 200/220 -> 170/250.
                cDensity = new Ch(k(0, 1), k(100, 1.35f), k(160, 1.35f), k(175, 1f), k(250, 0)),
                // C14: the arriving ease at 120 ms is EO, not EI (spec): with EI the radius barely moves in the first 33 ms and the first cells look unchanged; EO makes it visibly smaller in every one of cells 2-4.
                cRadius = new Ch(k(0, 1), k(120, 0.38f, E.EO), k(200, 0.25f)),
                cSwirl = new Ch(k(0, 1), k(120, 3.5f)), cCore = new Ch(k(0, 1), k(120, 3f), k(170, 3f), k(250, 0)),   // C15: core 200/220 -> 170/250 (see density)
                // C14: lift +0.45 -> +0.20 m. The cloud centre is at 0.7 m, so 0.9 m = the chest point the robot re-forms around; +0.45 made it drift up and away.
                cLift = new Ch(k(0, 0), k(120, 0.20f)),
                rDissolve = new Ch(k(90, 1), k(230, 0)), rAxis = 0f, rPuff = new Ch(k(90, 0.7f), k(230, 0, E.EO)),
                rTintA = new Ch(k(90, 0.9f), k(230, 0.2f), k(300, 0)), rTint = Violet, rEdge = PaleViolet2, rEdgeMul = 2.5f,   // C14: x5 -> x2.5, pale white scraps on the pale body
                 rEdgeW = new Ch(k(0, 0.10f)),
                rScale = new V3(u3(90, 1.12f), s3(215, 0.93f, 1.06f, 0.93f), s3(240, 1.06f, 0.95f, 1.06f), u3(300, 1)),
                eBlend = new Ch(k(60, 0), k(200, 1, E.SS)),
                eOpen = new Ch(k(0, 1), k(120, 1.2f), k(215, 0.55f), k(260, 1.1f), k(300, 1)),
                eSize = new Ch(k(200, 1.25f), k(300, 1)),
                events = new[]
                {
                    Sfx(0, "morph_condense", 0, true), Clip(90, "Morph_Condense"),
                    Sfx(215, "shift_solid"), Fov(215, -2f), Burst(215, "Sparks", 12), Ring(215, 0.4f, 1.6f, 250), Burst(215, "Dust", 8),
                },
            };

            // 3.6 Gas -> Liquid, "Rain down"
            d[MorphId.GasToLiquid] = new Track
            {
                from = MatterState.Gas, to = MatterState.Liquid,
                cRadius = new Ch(k(0, 1), k(110, 0.5f), k(230, 0.3f)),
                // C15: density 1.2 -> 0 took 10 ms (220 -> 230): cloud presence fell 1 -> 0 in one frame. Now 180 -> 265 (-40 / +35 ms), <= 0.23 per frame.
                cDensity = new Ch(k(0, 1), k(110, 1.2f), k(180, 1.2f), k(265, 0)),
                cTintA = new Ch(k(0, 0), k(110, 0.8f)), cTint = Cyan, cLift = new Ch(k(0, 0), k(110, -0.10f)),
                cCore = new Ch(k(0, 1), k(110, 1.5f), k(230, 0)),
                bAlpha = new Ch(k(110, 0), k(150, 1)), bLift = new Ch(k(110, 0.40f), k(230, 0, E.EI)),
                bScale = new V3(s3(110, 0.45f, 1.30f, 0.45f), s3(220, 0.60f, 1.50f, 0.60f), s3(235, 1.25f, 0.60f, 1.25f), s3(270, 0.93f, 1.10f, 0.93f), u3(300, 1)),
                eBlend = new Ch(k(110, 0), k(190, 1)),   // C15: hop 110 -> 150 ms became 110 -> 190 (+40): at 40 ms the anchor weight moved 0.42 per frame, a visible teleport when interrupted
                eOpen = new Ch(k(0, 1), k(100, 1.25f), k(235, 0.5f), k(260, 1.25f), k(300, 1)),
                events = new[]
                {
                    Sfx(0, "shift_liquid", 0, true), Fov(0, 1.5f, true),
                    Burst(90, "Rain", 12), Burst(140, "Rain", 12), Burst(190, "Rain", 12),   // C19a R1: 5 -> 12 per beat (thin, short, more numerous)
                    Sfx(235, "morph_splat"), Ring(235, 0.4f, 1.8f, 250), Burst(235, "SplatDrops", 12),
                },
            };

            // 3.8 Death (applied to whichever form is present; PlayerMorph composes the right section)
            d[MorphId.Death] = new Track
            {
                from = MatterState.Solid, to = MatterState.Solid,
                rDissolve = new Ch(k(0, 0), k(220, 1)), rAxis = 0f, rPuff = new Ch(k(0, 0), k(220, 0.5f)),
                rTint = Color.white, rEdge = Orange, rEdgeMul = 2f,   // C19a W1: white edge x5 made white shells; orange matches the death sparks
                 rEdgeW = new Ch(k(0, 0.10f)), rScale = new V3(u3(0, 1)),
                bEvap = new Ch(k(0, 0), k(220, 1)), bScale = new V3(u3(0, 1), s3(220, 1.4f, 0.3f, 1.4f)),
                bAlpha = new Ch(k(0, 1), k(220, 1), k(250, 0)),
                cRadius = new Ch(k(0, 1), k(220, 1.8f)), cDensity = new Ch(k(0, 1), k(220, 0)),
                eOpen = new Ch(k(0, 1), k(40, 1.3f), k(220, 0)),
                eGlow = new Ch(k(0, 1), k(60, 1), k(100, 0.55f), k(140, 1), k(180, 0.4f), k(220, 0)),   // C17: flicker lows 0.2 -> 0.55 / 0.4 (spec 0.2): _Glow stays above 0.5 until the dissolve is complete (220 ms)
                events = new MorphEvent[0],
            };

            // 3.8 Reform
            d[MorphId.Reform] = new Track
            {
                from = MatterState.Solid, to = MatterState.Solid,
                rDissolve = new Ch(k(0, 1), k(70, 1), k(300, 0)), rAxis = -1f,
                rTintA = new Ch(k(0, 0.6f), k(300, 0)), rTint = Frost, rEdge = Orange, rEdgeMul = 2f,   // C19a W1: orange edge (was frost x4, read white)
                 rEdgeW = new Ch(k(0, 0.10f)),
                rScale = new V3(u3(0, 1), u3(70, 1), s3(140, 0.90f, 1.10f, 0.90f), s3(300, 1.05f, 0.96f, 1.05f), u3(350, 1)),   // C17: scale 1 for the first 70 ms (spec: 0.90/1.10 from t = 0; now 1 until 70 ms, then eases to the 0.90/1.10 pose at 140 ms): the eyes follow the displaced head
                bAlpha = new Ch(k(0, 0), k(70, 0), k(300, 1)), bScale = new V3(u3(0, 1)),
                cDensity = new Ch(k(0, 0), k(70, 0), k(300, 1)), cRadius = new Ch(k(0, 1)), cCore = new Ch(k(0, 1)),
                eGlow = new Ch(k(0, 0), k(90, 1)), eOpen = new Ch(k(0, 0), k(90, 1.2f), k(350, 1)),
                events = new[] { Sfx(0, "morph_rise", 0, true), Clip(0, "Morph_Rise", 0.04f, 0.3f) },
            };
            return d;
        }

        public static IReadOnlyList<MorphEvent> Events(MorphId id) =>
            _tracks.TryGetValue(id, out var t) ? t.events : new MorphEvent[0];

        static float EvalOr(Ch c, float ms, float rest) => c == null ? rest : c.Eval(ms, rest);

        // ------------------------------------------------------------------ evaluation
        /// <summary>
        /// Pure function of (id, u in 0..1, accent). <paramref name="accent"/> with alpha &gt; 0 replaces the edge and tint colours
        /// (hazard shifts, CHARACTER_PLAN 3 rules); default(Color) keeps the table colours. At u &gt;= 1 a morph returns Rest(to).
        /// </summary>
        public static MorphFrame Evaluate(MorphId id, float u, Color accent)
        {
            if (!_tracks.TryGetValue(id, out var tr)) return Rest(MatterState.Solid);
            bool morph = id != MorphId.Death && id != MorphId.Reform;
            if (morph && u >= 1f) return Rest(tr.to);

            float ms = Mathf.Clamp01(u) * Duration(id) * 1000f;
            bool over = accent.a > 0f;
            var rest = morph ? Rest(tr.from) : Rest(MatterState.Solid);
            var f = rest;

            var r = rest.robot;
            r.dissolve = Mathf.Clamp01(EvalOr(tr.rDissolve, ms, r.dissolve));
            if (tr.rDissolve != null && r.dissolve > 0.0005f) r.axis = tr.rAxis;
            r.sag = EvalOr(tr.rSag, ms, r.sag);
            r.puff = EvalOr(tr.rPuff, ms, r.puff);
            r.tintAmount = EvalOr(tr.rTintA, ms, r.tintAmount);
            r.edgeWidth = EvalOr(tr.rEdgeW, ms, r.edgeWidth);
            if (tr.rScale != null) r.scale = tr.rScale.Eval(ms, r.scale);
            if (tr.rDissolve != null)
            {
                Color tint = over ? accent : tr.rTint, edge = over ? accent : tr.rEdge;
                // C14/C15: optional edge colour change over the track (rEdgeMix 0 = rEdge, 1 = rEdge2); hazard accent overrides it.
                if (!over && tr.rEdgeMix != null) edge = Color.Lerp(tr.rEdge, tr.rEdge2, Mathf.Clamp01(tr.rEdgeMix.Eval(ms, 0f)));
                tint.a = 1f;
                r.tint = tint;
                r.edge = new Color(edge.r * tr.rEdgeMul, edge.g * tr.rEdgeMul, edge.b * tr.rEdgeMul, 1f);
            }
            r.presence = 1f - r.dissolve;
            f.robot = r;

            var b = rest.blob;
            b.alpha = Mathf.Clamp01(EvalOr(tr.bAlpha, ms, b.alpha));
            b.lift = EvalOr(tr.bLift, ms, b.lift);
            b.boil = EvalOr(tr.bBoil, ms, b.boil);
            b.evap = EvalOr(tr.bEvap, ms, b.evap);
            b.tintAmount = EvalOr(tr.bTintA, ms, b.tintAmount);
            if (tr.bScale != null) b.scale = tr.bScale.Eval(ms, b.scale);
            if (tr.bTintA != null) { var c = over ? accent : tr.bTint; c.a = 1f; b.tint = c; }
            b.presence = b.alpha;
            f.blob = b;

            var cl = rest.cloud;
            cl.density = EvalOr(tr.cDensity, ms, cl.density);
            cl.radius = EvalOr(tr.cRadius, ms, cl.radius);
            cl.lift = EvalOr(tr.cLift, ms, cl.lift);
            cl.swirl = EvalOr(tr.cSwirl, ms, cl.swirl);
            cl.core = EvalOr(tr.cCore, ms, cl.core);
            cl.tintAmount = EvalOr(tr.cTintA, ms, cl.tintAmount);
            if (tr.cTintA != null) { var c = over ? accent : tr.cTint; c.a = 1f; cl.tint = c; }
            cl.presence = Mathf.Min(cl.density, 1f);
            f.cloud = cl;

            var e = rest.eyes;
            float blend = EvalOr(tr.eBlend, ms, 0f);
            e.w = Vector3.Lerp(UnitOf(tr.from), UnitOf(tr.to), blend);
            e.open = EvalOr(tr.eOpen, ms, e.open);
            e.size = EvalOr(tr.eSize, ms, e.size);
            e.glow = EvalOr(tr.eGlow, ms, e.glow);
            f.eyes = e;
            return f;
        }

        /// <summary>
        /// CHARACTER_PLAN 3.7 step 3: the u in {0, 1/32 ... 19/32} where the track's presence of both forms best matches the snapshot.
        /// A snapshot that does not show the target form yet starts the track at 0.
        /// </summary>
        public static float FindStart(MorphId id, in MorphFrame snapshot, MatterState from, MatterState to)
        {
            float target = snapshot.PresenceOf(to);
            if (target < 0.02f) return 0f;
            float leaving = snapshot.PresenceOf(from);
            float best = float.MaxValue, bestU = 0f;
            for (int i = 0; i <= 19; i++)
            {
                float u = i / 32f;
                var f = Evaluate(id, u, default);
                float cost = Mathf.Abs(f.PresenceOf(to) - target) + Mathf.Abs(f.PresenceOf(from) - leaving);
                if (cost < best - 1e-6f) { best = cost; bestU = u; }
            }
            return bestU;
        }
    }
}
