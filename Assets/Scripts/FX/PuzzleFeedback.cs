using UnityEngine;
using Stateless.World;

namespace Stateless.FX
{
    /// <summary>
    /// Visual feedback for one puzzle prefab (PLAN 6.3, T30). One component per prefab; the Kind picks the behaviour and the
    /// builder wires particle systems / light / glow material. Subscribes to the gameplay events only; gameplay never
    /// references this class. Sound calls (T31) use SfxPlayer.
    /// </summary>
    public class PuzzleFeedback : MonoBehaviour
    {
        public enum Kind { Crate, LiquidSocket, LiveWire, Lever, Fan, Heater, Cooler, Drain, Fuse, FuseSocket, Plate, Door }

        [SerializeField] private Kind kind;
        [Tooltip("Particle systems toggled by the element state (haze, streaks, dust ring, crate dust).")]
        [SerializeField] private ParticleSystem[] streams;
        [Tooltip("Burst systems: [0] main burst (sparks / droplets / frost), [1] ripple ring.")]
        [SerializeField] private ParticleSystem[] bursts;
        [SerializeField] private Light accentLight;
        [SerializeField] private Renderer glowRenderer;
        [Tooltip("Substring of the sub-material to drive (e.g. M_Heater). Empty = all materials of the renderer.")]
        [SerializeField] private string glowMaterial = "";
        [Tooltip("HDR emission colour of the 'on' state.")]
        [SerializeField, ColorUsage(false, true)] private Color glowColor = Color.white;
        [Tooltip("Optional second colour (fuse socket: seated = green).")]
        [SerializeField, ColorUsage(false, true)] private Color glowColorAlt = new Color(0x4D / 255f, 1f, 0x9A / 255f) * 3f;

        private static readonly int EmissionId = Shader.PropertyToID("_EmissionColor");
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

        private Material[] _mats;
        private Color[] _baseColors;
        private float _lightBase = -1f;
        private SignalSource _source;
        private HazardZone _hazard;
        private DraftZone _draft;
        private DoorSocket _socket;
        private Rigidbody _rb;
        private Carryable _carry;
        private SlidingDoor _door;
        private AudioSource _fanLoop;
        private float _scrapeT;

        private float _glow;        // 0..1 smoothed state
        private float _flash;       // seconds of light flash left
        private float _flickerT, _flickerV = 1f;
        private float _t;
        private bool _filledShown;

        private void Awake()
        {
            if (glowRenderer != null)
            {
                _mats = glowRenderer.materials; // instances: shared kit materials stay untouched
                _baseColors = new Color[_mats.Length];
                for (int i = 0; i < _mats.Length; i++)
                {
                    _mats[i].EnableKeyword("_EMISSION");
                    _mats[i].globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
                    _baseColors[i] = _mats[i].HasProperty(BaseColorId) ? _mats[i].GetColor(BaseColorId) : Color.white;
                }
            }
            if (accentLight != null) _lightBase = accentLight.intensity;
            _source = GetComponent<SignalSource>();
            _hazard = GetComponent<HazardZone>();
            _draft = GetComponent<DraftZone>();
            _socket = GetComponent<DoorSocket>();
            _rb = GetComponent<Rigidbody>();
            _carry = GetComponent<Carryable>();
            _door = GetComponent<SlidingDoor>();
            _flickerV = 1f;
        }

        private void OnEnable()
        {
            if (_source != null) _source.Changed += OnSource;
            if (_hazard != null) { _hazard.Converted += OnConverted; _hazard.Killed += OnKilled; _hazard.ActiveChanged += OnActive; }
            if (_draft != null) _draft.RunningChanged += OnRunning;
            if (_socket != null) _socket.Inserted += OnInserted;
            if (_door != null) _door.OpenChanged += OnDoor;

            // Initial state (no animation).
            switch (kind)
            {
                case Kind.Heater: _glow = _hazard == null || _hazard.IsActive ? 1f : 0f; SetStreams(_glow > 0f); break;
                case Kind.Fan: _glow = _draft == null || _draft.IsRunning ? 1f : 0f; SetStreams(_glow > 0f); UpdateFanLoop(_glow > 0f); break;
                case Kind.LiquidSocket: case Kind.Lever: _glow = _source != null && _source.IsActive ? 1f : 0f; break;
                case Kind.FuseSocket: _glow = _socket != null && _socket.IsFilled ? 1f : 0f; break;
                case Kind.Crate: SetStreams(false); break;
            }
        }

        private void OnDisable()
        {
            if (_source != null) _source.Changed -= OnSource;
            if (_hazard != null) { _hazard.Converted -= OnConverted; _hazard.Killed -= OnKilled; _hazard.ActiveChanged -= OnActive; }
            if (_draft != null) _draft.RunningChanged -= OnRunning;
            if (_socket != null) _socket.Inserted -= OnInserted;
            if (_door != null) _door.OpenChanged -= OnDoor;
            if (_fanLoop != null) _fanLoop.Stop();
        }

        private void OnDestroy()
        {
            if (_mats != null) foreach (var m in _mats) if (m != null) Destroy(m);
        }

        // ---------- events ----------
        private void OnSource(SignalSource s, bool on)
        {
            if (kind == Kind.LiquidSocket && on)
            {
                Emit(1, 1);   // ripple ring
                Emit(0, 16);  // droplets
                Sfx("fill");
            }
            else if (kind == Kind.Plate) Sfx(on ? "plate_down" : "plate_up");
            else if (kind == Kind.Lever && on) Sfx("lever");
        }

        private void OnConverted(Stateless.Player.MatterState from, Stateless.Player.MatterState to)
        {
            if (kind == Kind.LiveWire) { Emit(0, 30); _flash = 0.1f; Sfx("zap"); }
            else if (kind == Kind.Cooler) { Emit(0, 20); Sfx("frost"); }
            else if (kind == Kind.Heater) { Emit(0, 0); Sfx("hiss"); }
        }

        private void OnKilled() { if (kind == Kind.Drain) { Emit(0, 24); Sfx("drain"); } }

        private void OnActive(bool active) { if (kind == Kind.Heater) { SetStreams(active); if (!active) Sfx("power_down", 0.6f); } }

        private void OnRunning(bool running)
        {
            if (kind != Kind.Fan) return;
            SetStreams(running);
            UpdateFanLoop(running);
            if (!running) Sfx("power_down", 0.6f);
        }

        private void UpdateFanLoop(bool running)
        {
            if (_fanLoop == null && running) _fanLoop = SfxPlayer.Loop("fan_loop", transform);
            if (_fanLoop == null) return;
            if (running && !_fanLoop.isPlaying) _fanLoop.Play();
            else if (!running && _fanLoop.isPlaying) _fanLoop.Stop();
        }

        private void OnDoor(bool open) => Sfx(open ? "door_open" : "shutter");

        private void Sfx(string id, float volume = 1f) => SfxPlayer.Play(id, transform.position, volume);

        private void OnInserted() { if (kind == Kind.FuseSocket) { Emit(0, 20); Sfx("socket"); } }

        // ---------- helpers ----------
        private void Emit(int index, int count)
        {
            if (bursts == null || index >= bursts.Length || bursts[index] == null || count <= 0) return;
            bursts[index].Emit(count);
        }

        private void SetStreams(bool on)
        {
            if (streams == null) return;
            foreach (var s in streams)
            {
                if (s == null) continue;
                var em = s.emission; em.enabled = on;
            }
        }

        private void SetGlow(Color emission, float baseMul = 1f)
        {
            if (_mats == null) return;
            for (int i = 0; i < _mats.Length; i++)
            {
                if (_mats[i] == null) continue;
                if (!string.IsNullOrEmpty(glowMaterial) && !_mats[i].name.Contains(glowMaterial)) continue;
                _mats[i].SetColor(EmissionId, emission);
                if (baseMul != 1f && _mats[i].HasProperty(BaseColorId))
                {
                    var b = _baseColors[i] * baseMul; b.a = _baseColors[i].a;
                    _mats[i].SetColor(BaseColorId, b);
                }
            }
        }

        private void SetLight(float k, bool enabledWhenPositive = true)
        {
            if (accentLight == null) return;
            accentLight.intensity = _lightBase * k;
            if (enabledWhenPositive) accentLight.enabled = k > 0.01f;
        }

        // ---------- per-frame ----------
        private void Update()
        {
            float dt = Time.deltaTime;
            _t += dt;
            switch (kind)
            {
                case Kind.Crate: UpdateCrate(); break;
                case Kind.LiquidSocket: UpdateSocket(dt); break;
                case Kind.LiveWire: UpdateWire(dt); break;
                case Kind.Lever: UpdateLever(dt); break;
                case Kind.Heater: UpdateHeater(dt); break;
                case Kind.Fuse: UpdateFuse(); break;
                case Kind.FuseSocket: UpdateFuseSocket(dt); break;
                case Kind.Fan: UpdateFan(dt); break;
            }
        }

        private void UpdateFan(float dt)
        {
            if (_mats == null) return;
            bool running = _draft == null || _draft.IsRunning;
            _glow = Mathf.MoveTowards(_glow, running ? 1f : 0f, dt / 0.6f);
            // glowColor already carries the x1.5; stopped = band emission off and base colour dimmed.
            SetGlow(glowColor * _glow, Mathf.Lerp(0.3f, 1f, _glow));
        }

        private void UpdateCrate()
        {
            if (_rb == null || streams == null || streams.Length == 0 || streams[0] == null) return;
            Vector3 v = _rb.linearVelocity; v.y = 0f;
            float speed = v.magnitude;
            var em = streams[0].emission;
            em.enabled = speed > 0.3f;
            _scrapeT -= Time.deltaTime;
            if (speed > 0.3f && _scrapeT <= 0f) { _scrapeT = 0.22f; Sfx("scrape", Mathf.Clamp01(speed / 3f) * 0.6f); }
            if (speed > 0.3f)
            {
                // Trailing edge of the crate (half-width 0.98), on the floor.
                streams[0].transform.position = _rb.position - v.normalized * 1.0f + new Vector3(0f, -0.9f, 0f);
                em.rateOverTime = 8f;
            }
        }

        private void UpdateSocket(float dt)
        {
            bool on = _source != null && _source.IsActive;
            _glow = Mathf.MoveTowards(_glow, on ? 1f : 0f, dt / 0.3f);
            float shimmer = 1f + 0.15f * Mathf.Sin(_t * Mathf.PI * 2f * 1.5f);
            // Fill: dark -> cyan, emission x2 (glowColor is the x1 emission colour).
            SetGlow(glowColor * (2f * shimmer * _glow));
            SetLight(Mathf.Lerp(0.35f, 1f, _glow) * (on ? shimmer : 1f), false);
        }

        private void UpdateWire(float dt)
        {
            _flickerT -= dt;
            if (_flickerT <= 0f)
            {
                _flickerT = Random.Range(0.05f, 0.2f);
                _flickerV = Random.Range(0.6f, 1f);   // 0.6..1 of the x5 max => x3..x5
            }
            SetGlow(glowColor * (5f * _flickerV));
            if (accentLight != null)
            {
                _flash = Mathf.Max(0f, _flash - dt);
                accentLight.intensity = _flash > 0f ? 6f : _lightBase * (0.5f + _flickerV);
            }
        }

        private void UpdateLever(float dt)
        {
            bool on = _source != null && _source.IsActive;
            _glow = Mathf.MoveTowards(_glow, on ? 1f : 0f, dt / 0.15f);
            SetGlow(glowColor * (3f * _glow));
            SetLight(_glow);
        }

        private void UpdateHeater(float dt)
        {
            bool active = _hazard == null || _hazard.IsActive;
            _glow = Mathf.MoveTowards(_glow, active ? 1f : 0f, dt / 1.0f);
            // x3 -> x0.15 over 1.0 s (glowColor already carries the x3).
            float mult = Mathf.Lerp(0.05f, 1f, _glow);
            SetGlow(glowColor * mult, Mathf.Lerp(0.25f, 1f, _glow));
            if (accentLight != null)
            {
                float flicker = 1f + 0.1f * Mathf.Sin(_t * 17f) * Mathf.Sin(_t * 5.3f);
                accentLight.intensity = _lightBase * _glow * flicker;
                accentLight.enabled = _glow > 0.01f;
            }
        }

        private void UpdateFuse()
        {
            bool seated = _carry != null && GetComponentInParent<DoorSocket>() != null;
            float mult = seated ? 1f : 1.5f + 0.5f * Mathf.Sin(_t * Mathf.PI * 2f);
            SetGlow(glowColor * mult);
        }

        private void UpdateFuseSocket(float dt)
        {
            bool filled = _socket != null && _socket.IsFilled;
            _glow = Mathf.MoveTowards(_glow, filled ? 1f : 0f, dt / 0.12f);
            float pulse = 0.5f + 0.5f * Mathf.Sin(_t * Mathf.PI * 2f);
            Color empty = glowColor * Mathf.Lerp(0.8f, 2.5f, pulse);
            SetGlow(Color.Lerp(empty, glowColorAlt, _glow));
            if (filled != _filledShown) _filledShown = filled;
        }
    }
}
