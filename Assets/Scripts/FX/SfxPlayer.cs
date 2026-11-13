using System;
using System.Collections.Generic;
using UnityEngine;

namespace Stateless.FX
{
    /// <summary>
    /// Procedural sound (PLAN 6.4, T31). Every clip is synthesised in code on first use (no audio files).
    /// All one-shot clips share the same shaping: short attack, exponential decay, a few ms fade in/out so there
    /// are no clicks, and a soft low-pass on harsh waveforms. Looping clips are built from integer-frequency
    /// sines so they repeat seamlessly. Master volume 0.5.
    /// </summary>
    public static class SfxPlayer
    {
        public const float MasterVolume = 0.5f;
        const int SampleRate = 32000;
        const int PoolSize = 16;

        public static readonly string[] Ids =
        {
            "shift_solid", "shift_liquid", "shift_gas", "deny", "plate_down", "plate_up", "door_open", "fill", "zap",
            "lever", "fan_loop", "death", "checkpoint", "socket", "hiss", "frost", "drain", "scrape", "shutter",
            "power_down", "pickup", "drop", "land", "morph_splat", "morph_rise", "morph_condense"
        };

        static Dictionary<string, AudioClip> _clips;
        static Dictionary<string, float> _lastPlay;
        static AudioSource[] _pool;
        static int _next;
        static GameObject _host;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { _clips = null; _lastPlay = null; _pool = null; _host = null; _next = 0; }

        // ------------------------------------------------------------------ public API
        /// <summary>Returns the clip for an id (synthesised once), or null with a warning when the id is unknown.</summary>
        public static AudioClip GetClip(string id)
        {
            if (_clips == null) _clips = new Dictionary<string, AudioClip>();
            if (_clips.TryGetValue(id, out var clip) && clip != null) return clip;
            float[] data = Synthesize(id, out bool loop);
            if (data == null) { Debug.LogWarning($"[Sfx] clip not found: '{id}'"); return null; }
            clip = AudioClip.Create("sfx_" + id, data.Length, 1, SampleRate, false);
            clip.SetData(data, 0);
            _clips[id] = clip;
            return clip;
        }

        public static void Play(string id, Vector3 position, float volume = 1f)
        {
            var clip = GetClip(id);
            if (clip == null) return;
            if (_lastPlay == null) _lastPlay = new Dictionary<string, float>();
            float now = Time.unscaledTime;
            if (_lastPlay.TryGetValue(id, out float last) && now - last < 0.04f) return; // no machine-gun stacking
            _lastPlay[id] = now;

            EnsurePool();
            var src = _pool[_next]; _next = (_next + 1) % PoolSize;
            src.Stop();
            src.transform.position = position;
            src.clip = clip;
            src.loop = false;
            src.volume = Mathf.Clamp01(volume) * MasterVolume;
            src.pitch = 1f;
            src.Play();
        }

        /// <summary>Creates a looping source on <paramref name="follow"/> (not started until you call Play on it).</summary>
        public static AudioSource Loop(string id, Transform follow)
        {
            var clip = GetClip(id);
            if (clip == null || follow == null) return null;
            var go = new GameObject("Sfx_" + id);
            go.transform.SetParent(follow, false);
            var src = go.AddComponent<AudioSource>();
            Configure(src);
            src.clip = clip;
            src.loop = true;
            src.volume = MasterVolume;
            return src;
        }

        // ------------------------------------------------------------------ pool
        static void Configure(AudioSource s)
        {
            s.playOnAwake = false;
            s.spatialBlend = 0.5f;
            s.rolloffMode = AudioRolloffMode.Linear;
            s.minDistance = 8f;
            s.maxDistance = 45f;
            s.dopplerLevel = 0f;
        }

        static void EnsurePool()
        {
            if (_host != null && _pool != null) return;
            _host = new GameObject("SfxPlayer") { hideFlags = HideFlags.HideAndDontSave };
            _pool = new AudioSource[PoolSize];
            for (int i = 0; i < PoolSize; i++)
            {
                _pool[i] = _host.AddComponent<AudioSource>();
                Configure(_pool[i]);
            }
        }

        // ------------------------------------------------------------------ synthesis helpers
        static System.Random Rng(string id) => new System.Random(id.GetHashCode() ^ 0x5EED);

        static float[] Render(float dur, Func<float, float> f)
        {
            int n = Mathf.CeilToInt(dur * SampleRate);
            var a = new float[n];
            for (int i = 0; i < n; i++) a[i] = f(i / (float)SampleRate);
            return a;
        }

        static float Noise(System.Random r) => (float)(r.NextDouble() * 2.0 - 1.0);

        /// <summary>Phase (radians) of an exponential sweep f0 to f1 over d seconds.</summary>
        static float SweepPhase(float f0, float f1, float d, float t)
        {
            float ratio = f1 / f0;
            if (Mathf.Abs(ratio - 1f) < 1e-4f) return 2f * Mathf.PI * f0 * t;
            float k = Mathf.Log(ratio) / d;
            return 2f * Mathf.PI * f0 * (Mathf.Exp(k * t) - 1f) / k;
        }

        static float Env(float t, float attack, float tau) => Mathf.Min(1f, t / attack) * Mathf.Exp(-t / tau);
        static float Smooth(float x) { x = Mathf.Clamp01(x); return x * x * (3f - 2f * x); }
        static float SoftSquare(float phase) => (float)Math.Tanh(4.0 * Math.Sin(phase));
        static float Saw(float phase) { float p = phase / (2f * Mathf.PI); return 2f * (p - Mathf.Floor(p)) - 1f; }

        static void LowPass(float[] a, float cutoff)
        {
            float k = 1f - Mathf.Exp(-2f * Mathf.PI * cutoff / SampleRate);
            float y = 0f;
            for (int i = 0; i < a.Length; i++) { y += k * (a[i] - y); a[i] = y; }
        }

        static void HighPass(float[] a, float cutoff)
        {
            float k = 1f - Mathf.Exp(-2f * Mathf.PI * cutoff / SampleRate);
            float lp = 0f;
            for (int i = 0; i < a.Length; i++) { lp += k * (a[i] - lp); a[i] -= lp; }
        }

        /// <summary>Adds src into dst starting at offset seconds.</summary>
        static void Mix(float[] dst, float[] src, float offset, float gain = 1f)
        {
            int o = Mathf.RoundToInt(offset * SampleRate);
            for (int i = 0; i < src.Length && o + i < dst.Length; i++) dst[o + i] += src[i] * gain;
        }

        /// <summary>Normalise to a peak level and fade the edges so a clip never clicks.</summary>
        static float[] Finish(float[] a, float level, bool loop = false)
        {
            float peak = 1e-6f;
            for (int i = 0; i < a.Length; i++) peak = Mathf.Max(peak, Mathf.Abs(a[i]));
            float g = level / peak;
            int fadeIn = Mathf.Min(a.Length / 2, Mathf.RoundToInt(0.004f * SampleRate));
            int fadeOut = Mathf.Min(a.Length / 2, Mathf.RoundToInt(0.012f * SampleRate));
            for (int i = 0; i < a.Length; i++)
            {
                float s = a[i] * g;
                if (!loop)
                {
                    if (i < fadeIn) s *= i / (float)fadeIn;
                    int fromEnd = a.Length - 1 - i;
                    if (fromEnd < fadeOut) s *= fromEnd / (float)fadeOut;
                }
                a[i] = s;
            }
            return a;
        }

        // ------------------------------------------------------------------ recipes
        static float[] Synthesize(string id, out bool loop)
        {
            loop = false;
            var rng = Rng(id);
            switch (id)
            {
                case "shift_solid": // low thunk: soft 110 Hz square dropping in pitch + sub sine
                {
                    var a = Render(0.15f, t =>
                    {
                        float ph = SweepPhase(150f, 75f, 0.15f, t);
                        return (0.6f * SoftSquare(ph) + 0.7f * Mathf.Sin(ph * 0.5f)) * Env(t, 0.004f, 0.05f);
                    });
                    LowPass(a, 650f);
                    return Finish(a, 0.7f);
                }
                case "shift_liquid": // bubbly blip: sine sweep 600 -> 200 with a quick wobble
                {
                    var a = Render(0.2f, t =>
                    {
                        float ph = SweepPhase(600f, 200f, 0.2f, t);
                        float wob = 1f + 0.35f * Mathf.Sin(2f * Mathf.PI * 30f * t);
                        return (Mathf.Sin(ph) + 0.2f * Mathf.Sin(ph * 2f)) * wob * Env(t, 0.006f, 0.08f);
                    });
                    return Finish(a, 0.5f);
                }
                case "shift_gas": // airy whoosh: band-passed noise with a soft swell
                {
                    var a = Render(0.3f, t => Noise(rng) * Env(t, 0.07f, 0.11f));
                    LowPass(a, 2600f); HighPass(a, 450f);
                    return Finish(a, 0.5f);
                }
                case "morph_splat": // C09 wet slap: 0.12 s noise burst low-passed at 900 Hz + 160 -> 90 Hz sine drop
                {
                    var a = Render(0.14f, t =>
                    {
                        float ph = SweepPhase(160f, 90f, 0.14f, t);
                        return Mathf.Sin(ph) * 0.8f * Env(t, 0.003f, 0.05f);
                    });
                    var n = Render(0.12f, t => Noise(rng) * Env(t, 0.002f, 0.035f));
                    LowPass(n, 900f);
                    Mix(a, n, 0f, 1.1f);
                    return Finish(a, 0.5f);
                }
                case "morph_rise": // C09 sine sweep 220 -> 520 Hz over 0.16 s + a soft noise layer
                {
                    var a = Render(0.16f, t =>
                    {
                        float ph = SweepPhase(220f, 520f, 0.16f, t);
                        return Mathf.Sin(ph) * Smooth(t / 0.03f) * (1f - Smooth((t - 0.10f) / 0.06f));
                    });
                    var n = Render(0.16f, t => Noise(rng) * 0.5f * Smooth(t / 0.05f) * (1f - Smooth((t - 0.10f) / 0.06f)));
                    LowPass(n, 2200f); HighPass(n, 500f);
                    Mix(a, n, 0f, 0.5f);
                    return Finish(a, 0.4f);
                }
                case "morph_condense": // C09 noise swell 0.14 s band-passed around 1.2 kHz, ending in a 300 Hz tick
                {
                    var a = Render(0.2f, t =>
                    {
                        float swell = t < 0.14f ? Smooth(t / 0.14f) : 0f;
                        return Noise(rng) * swell;
                    });
                    HighPass(a, 800f); LowPass(a, 1700f);
                    var tick = Render(0.05f, t => Mathf.Sin(2f * Mathf.PI * 300f * t) * Env(t, 0.002f, 0.015f));
                    Mix(a, tick, 0.14f, 1.4f);
                    return Finish(a, 0.45f);
                }
                case "deny": // two short low blips
                {
                    var a = new float[Mathf.CeilToInt(0.22f * SampleRate)];
                    var blip = Render(0.08f, t => SoftSquare(2f * Mathf.PI * 180f * t) * Env(t, 0.004f, 0.035f));
                    LowPass(blip, 900f);
                    Mix(a, blip, 0f); Mix(a, blip, 0.11f);
                    return Finish(a, 0.5f);
                }
                case "plate_down":
                {
                    var a = Render(0.1f, t =>
                    {
                        float ph = SweepPhase(120f, 60f, 0.1f, t);
                        return (Mathf.Sin(ph) + 0.4f * SoftSquare(2f * Mathf.PI * 90f * t)) * Env(t, 0.003f, 0.035f);
                    });
                    LowPass(a, 500f);
                    return Finish(a, 0.65f);
                }
                case "plate_up":
                {
                    var a = Render(0.08f, t => Mathf.Sin(SweepPhase(140f, 190f, 0.08f, t)) * Env(t, 0.003f, 0.03f));
                    return Finish(a, 0.45f);
                }
                case "door_open": // slow low rumble: filtered 55 Hz saw + noise, soft in and out
                {
                    var a = Render(1.0f, t =>
                    {
                        float ph = SweepPhase(55f, 68f, 1f, t);
                        float env = Smooth(t / 0.18f) * (1f - Smooth((t - 0.65f) / 0.35f));
                        return (Saw(ph) + 0.5f * Noise(rng)) * env;
                    });
                    LowPass(a, 280f); LowPass(a, 280f);
                    return Finish(a, 0.55f);
                }
                case "fill": // rising sine 300 -> 900 with a gentle bubble wobble
                {
                    var a = Render(0.35f, t =>
                    {
                        float ph = SweepPhase(300f, 900f, 0.35f, t);
                        float wob = 1f + 0.2f * Mathf.Sin(2f * Mathf.PI * 22f * t);
                        return Mathf.Sin(ph) * wob * Env(t, 0.02f, 0.2f);
                    });
                    return Finish(a, 0.45f);
                }
                case "zap": // noise gated by a 40 Hz square (smoothed)
                {
                    var a = Render(0.25f, t =>
                    {
                        float gate = 0.5f + 0.5f * (float)Math.Tanh(3.0 * Math.Sin(2.0 * Math.PI * 40.0 * t));
                        return Noise(rng) * (0.15f + 0.85f * gate) * Env(t, 0.004f, 0.11f);
                    });
                    LowPass(a, 4000f); HighPass(a, 200f);
                    return Finish(a, 0.5f);
                }
                case "lever": // 200 Hz click + 100 Hz thud
                {
                    var a = new float[Mathf.CeilToInt(0.2f * SampleRate)];
                    var click = Render(0.04f, t => Mathf.Sin(2f * Mathf.PI * 200f * t) * Mathf.Exp(-t / 0.006f));
                    var thud = Render(0.15f, t => Mathf.Sin(2f * Mathf.PI * 100f * t) * Env(t, 0.004f, 0.05f));
                    Mix(a, click, 0f, 0.8f); Mix(a, thud, 0.02f, 0.9f);
                    return Finish(a, 0.6f);
                }
                case "fan_loop": // low-passed noise made of integer-frequency sines so it loops seamlessly
                {
                    loop = true;
                    int n = SampleRate; // exactly 1 s
                    var a = new float[n];
                    for (int f = 60; f <= 420; f += 3)
                    {
                        float amp = 60f / f;
                        float phase = (float)(rng.NextDouble() * Math.PI * 2.0);
                        for (int i = 0; i < n; i++) a[i] += amp * Mathf.Sin(2f * Mathf.PI * f * i / n + phase);
                    }
                    for (int i = 0; i < n; i++) a[i] *= 1f + 0.15f * Mathf.Sin(2f * Mathf.PI * 5f * i / n);
                    return Finish(a, 0.3f, true);
                }
                case "death": // falling sine 400 -> 60
                {
                    var a = Render(0.6f, t =>
                    {
                        float ph = SweepPhase(400f, 60f, 0.6f, t);
                        return (Mathf.Sin(ph) + 0.3f * Mathf.Sin(ph * 0.5f)) * Env(t, 0.006f, 0.28f);
                    });
                    return Finish(a, 0.6f);
                }
                case "checkpoint": return TwoNotes(660f, 880f, 0.12f, 0.28f, 0.5f);
                case "socket": return TwoNotes(880f, 1320f, 0.09f, 0.22f, 0.4f);
                case "hiss":
                {
                    var a = Render(0.3f, t => Noise(rng) * Env(t, 0.03f, 0.1f));
                    HighPass(a, 1800f); LowPass(a, 7000f);
                    return Finish(a, 0.4f);
                }
                case "frost": // icy hiss with a couple of glassy partials
                {
                    var a = Render(0.3f, t =>
                    {
                        float n = Noise(rng) * 0.6f;
                        float tone = 0.35f * Mathf.Sin(2f * Mathf.PI * 3100f * t) + 0.25f * Mathf.Sin(2f * Mathf.PI * 4300f * t);
                        return (n + tone) * Env(t, 0.01f, 0.09f);
                    });
                    HighPass(a, 2500f);
                    return Finish(a, 0.4f);
                }
                case "drain": // gurgle: noise whose brightness falls
                {
                    int n = Mathf.CeilToInt(0.3f * SampleRate);
                    var a = new float[n];
                    float y = 0f;
                    for (int i = 0; i < n; i++)
                    {
                        float t = i / (float)SampleRate;
                        float cutoff = Mathf.Lerp(2200f, 250f, t / 0.3f);
                        float k = 1f - Mathf.Exp(-2f * Mathf.PI * cutoff / SampleRate);
                        y += k * (Noise(rng) - y);
                        a[i] = y * Env(t, 0.02f, 0.14f) * (1f + 0.4f * Mathf.Sin(2f * Mathf.PI * 18f * t));
                    }
                    return Finish(a, 0.5f);
                }
                case "scrape":
                {
                    var a = Render(0.2f, t => Noise(rng) * Env(t, 0.02f, 0.09f));
                    LowPass(a, 1300f); HighPass(a, 180f);
                    return Finish(a, 0.4f);
                }
                case "shutter": // two clacks
                {
                    var a = new float[Mathf.CeilToInt(0.28f * SampleRate)];
                    var clack = Render(0.1f, t => (Noise(rng) * 0.7f + Mathf.Sin(2f * Mathf.PI * 150f * t)) * Env(t, 0.002f, 0.025f));
                    LowPass(clack, 1600f);
                    Mix(a, clack, 0f); Mix(a, clack, 0.13f, 0.7f);
                    return Finish(a, 0.5f);
                }
                case "power_down":
                {
                    var a = Render(0.3f, t =>
                    {
                        float ph = SweepPhase(320f, 70f, 0.3f, t);
                        return (Mathf.Sin(ph) + 0.3f * Saw(ph)) * Env(t, 0.004f, 0.14f);
                    });
                    LowPass(a, 900f);
                    return Finish(a, 0.5f);
                }
                case "pickup":
                {
                    var a = Render(0.12f, t => (Mathf.Sin(SweepPhase(380f, 640f, 0.12f, t)) + 0.15f * Noise(rng)) * Env(t, 0.004f, 0.06f));
                    LowPass(a, 2500f);
                    return Finish(a, 0.4f);
                }
                case "drop":
                {
                    var a = Render(0.15f, t => (Mathf.Sin(SweepPhase(130f, 70f, 0.15f, t)) + 0.35f * Noise(rng)) * Env(t, 0.003f, 0.05f));
                    LowPass(a, 700f);
                    return Finish(a, 0.55f);
                }
                case "land":
                {
                    var a = Render(0.12f, t => (Mathf.Sin(SweepPhase(100f, 60f, 0.12f, t)) + 0.3f * Noise(rng)) * Env(t, 0.003f, 0.04f));
                    LowPass(a, 600f);
                    return Finish(a, 0.55f);
                }
            }
            return null;
        }

        static float[] TwoNotes(float f1, float f2, float gap, float noteLen, float level)
        {
            var a = new float[Mathf.CeilToInt((gap + noteLen) * SampleRate)];
            Func<float, float[]> note = f => Render(noteLen, t =>
                (Mathf.Sin(2f * Mathf.PI * f * t) + 0.25f * Mathf.Sin(2f * Mathf.PI * f * 2f * t)) * Env(t, 0.005f, 0.09f));
            Mix(a, note(f1), 0f, 0.8f);
            Mix(a, note(f2), gap);
            return Finish(a, level);
        }
    }
}
