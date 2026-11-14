using Stateless.Player;
using UnityEngine;
using UnityEngine.Rendering;

namespace Stateless.FX
{
    /// <summary>
    /// The Gas cloud (CHARACTER_PLAN 2.5, 5.5). Visual_Gas holds one pivot, Cloud, which holds Body (local-space puffs), Wisps (world-space trail),
    /// Core (additive billboard quad), Motes (orbiting sparks) and CoreLight. <see cref="Apply"/> is the C05 morph contract:
    /// radius/lift/stretch go on the Cloud pivot (Visual_Gas itself stays at scale 1), density drives emission rates and alpha, swirl the orbital
    /// speeds, core the quad and the light, tint the colour of the puffs.
    /// Movement response (all smoothed, all driven by the PlayerMotor velocity): Body shape trails the velocity, the pivot stretches along it
    /// (12 % at 4.6 m/s), rising adds 15 % Y and doubles the Wisps rate, idle breath +-4 % at 0.5 Hz.
    /// </summary>
    public class GasCloudVisual : MonoBehaviour
    {
        public const float CenterY = 0.7f;

        private Transform _cloud, _core;
        private ParticleSystem _body, _wisps, _motes;
        private ParticleSystemRenderer _bodyR, _wispsR;
        private MeshRenderer _coreR;
        private Light _light;
        private PlayerMotor _motor;
        private MaterialPropertyBlock _mpb;

        private bool _inited, _needsWarm;
        private float _bodyRadial, _motesRadial;
        private ParticleSystem.Particle[] _buf = new ParticleSystem.Particle[256];
        private const float ImplodeMaxLife = 0.22f;   // C14: while imploding no particle outlives 220 ms
        // C15: the authored violet of the puffs (colour-over-lifetime #CDB8FF -> #A57BFF, wisps #D9CCFF -> #B68CFF, averaged). The tint is converted to a multiplier of this base.
        private static readonly Color AuthoredViolet = new Color(0.51f, 0.38f, 0.93f);   // E2: deeper violet (#9B78FF -> #5A2EC8 body, #B396FF -> #6D44DD wisps)
        private float _bodyRate, _wispsRate, _wispsDist, _motesRate, _bodyOrbit, _motesOrbit, _lightBase;
        private Vector3 _bodyShapePos, _wispShapePos;
        private Color _coreBase = Color.white;

        private CloudPose _pose = new CloudPose { presence = 1f, density = 1f, radius = 1f, swirl = 1f, core = 1f, tint = Color.white };

        // smoothed motion state
        private Vector3 _vel;
        private float _rise;
        private Vector3 _lookDir = Vector3.forward;
        private float _breathPhase, _bobPhase, _pulsePhase;

        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

        private void Init()
        {
            if (_inited) return;
            _inited = true;
            _cloud = transform.Find("Cloud");
            if (_cloud == null) return;
            _body = Sys("Body", out _bodyR);
            _wisps = Sys("Wisps", out _wispsR);
            _motes = Sys("Motes", out _);
            _core = _cloud.Find("Core");
            if (_core != null) _coreR = _core.GetComponent<MeshRenderer>();
            var lt = _cloud.Find("CoreLight");
            if (lt != null) _light = lt.GetComponent<Light>();
            _motor = GetComponentInParent<PlayerMotor>();
            _mpb = new MaterialPropertyBlock();

            if (_body != null)
            {
                _bodyRate = _body.emission.rateOverTime.constant;
                _bodyOrbit = _body.velocityOverLifetime.orbitalY.constant; _bodyRadial = _body.velocityOverLifetime.radial.constant;
                _bodyShapePos = _body.shape.position;
            }
            if (_wisps != null)
            {
                _wispsRate = _wisps.emission.rateOverTime.constant;
                _wispsDist = _wisps.emission.rateOverDistance.constant;
                _wispShapePos = _wisps.shape.position;
            }
            if (_motes != null)
            {
                _motesRate = _motes.emission.rateOverTime.constant;
                _motesOrbit = _motes.velocityOverLifetime.orbitalY.constant; _motesRadial = _motes.velocityOverLifetime.radial.constant;
            }
            if (_light != null) _lightBase = _light.intensity;
            if (_coreR != null && _coreR.sharedMaterial != null) _coreBase = _coreR.sharedMaterial.GetColor(BaseColorId);
            _breathPhase = Random.value * 6.28f;
            _bobPhase = Random.value * 6.28f;
            Pose(_pose);
        }

        private ParticleSystem Sys(string n, out ParticleSystemRenderer r)
        {
            var t = _cloud.Find(n);
            r = t != null ? t.GetComponent<ParticleSystemRenderer>() : null;
            return t != null ? t.GetComponent<ParticleSystem>() : null;
        }

        private void Awake() { Init(); }

        private void OnEnable()
        {
            Init();
            _needsWarm = true;
            RenderPipelineManager.beginCameraRendering += OnBeginCamera;
        }

        private void OnDisable()
        {
            RenderPipelineManager.beginCameraRendering -= OnBeginCamera;
        }

        /// <summary>Core quad faces whichever camera is about to render (strip cameras included).</summary>
        private void OnBeginCamera(ScriptableRenderContext ctx, Camera cam)
        {
            if (_core != null) _core.rotation = cam.transform.rotation;
        }

        /// <summary>Fills the cloud instantly when it is switched on (no 1.4 s of empty sky): the Body is simulated ahead at full rate.</summary>
        private void Warm()
        {
            _needsWarm = false;
            if (_body != null)
            {
                var em = _body.emission; var rate = em.rateOverTime; em.rateOverTime = _bodyRate;
                _body.Clear(true);
                _body.Simulate(1.1f, true, true, true);
                _body.Play();
                em.rateOverTime = rate;
            }
            if (_motes != null)
            {
                var em = _motes.emission; var rate = em.rateOverTime; em.rateOverTime = _motesRate;
                _motes.Clear(true);
                _motes.Simulate(0.8f, true, true, true);
                _motes.Play();
                em.rateOverTime = rate;
            }
            if (_wisps != null) { _wisps.Clear(true); _wisps.Play(); }
        }

        public void Apply(in CloudPose p)
        {
            Init();
            _pose = p;
            Pose(p);
        }

        private void Pose(in CloudPose p)
        {
            if (_cloud == null) return;
            float d = Mathf.Max(0f, p.density);
            float sat = Mathf.Min(d, 1f);
            if (_body != null)
            {
                var em = _body.emission; em.rateOverTime = _bodyRate * d;
                var vel = _body.velocityOverLifetime; vel.orbitalY = _bodyOrbit * p.swirl;
                vel.radial = _bodyRadial - 3f * Mathf.Max(0f, p.swirl - 1f);   // C14 (plan 14): pulled into the chest point while swirl > 1
            }
            if (_wisps != null)
            {
                var em = _wisps.emission; em.rateOverTime = _wispsRate * d * (1f + _rise); em.rateOverDistance = _wispsDist * d;
            }
            if (_motes != null)
            {
                var em = _motes.emission; em.rateOverTime = _motesRate * d;
                var vel = _motes.velocityOverLifetime; vel.orbitalY = _motesOrbit * p.swirl;
                vel.radial = _motesRadial - 3f * Mathf.Max(0f, p.swirl - 1f);
            }
            // Tint: lerp white (the authored violet) toward the pose tint; density above 1 brightens, below 1 fades.
            // C15: the MPB colour MULTIPLIES the violet over-lifetime colour, so a cyan tint went dark (violet x cyan). The tint is now a per-channel
            // multiplier chosen so that (authored violet x multiplier) lands on the tint itself at amount 1: violet cloud -> cyan, not mud.
            Color target = Color.Lerp(AuthoredViolet, p.tint, Mathf.Clamp01(p.tintAmount));
            Color tint = new Color(Mathf.Clamp(target.r / AuthoredViolet.r, 0f, 2f), Mathf.Clamp(target.g / AuthoredViolet.g, 0f, 2f), Mathf.Clamp(target.b / AuthoredViolet.b, 0f, 2f));
            float bright = 1f + Mathf.Clamp(d - 1f, 0f, 0.35f);
            var c = new Color(tint.r * bright, tint.g * bright, tint.b * bright, sat);
            Write(_bodyR, c);
            Write(_wispsR, c);
            if (_light != null) _light.intensity = _lightBase * Mathf.Max(0f, p.core) * Mathf.Min(sat * 2f, 1f);
        }

        private void Write(Renderer r, Color c)
        {
            if (r == null) return;
            r.GetPropertyBlock(_mpb);
            _mpb.SetColor(BaseColorId, c);
            r.SetPropertyBlock(_mpb);
        }

        private void LateUpdate()
        {
            if (_cloud == null) return;
            if (_needsWarm) Warm();
            float dt = Mathf.Max(Time.deltaTime, 1e-4f);
            Vector3 v = _motor != null ? _motor.Velocity : Vector3.zero;
            _vel = Vector3.Lerp(_vel, v, 1f - Mathf.Exp(-8f * dt));
            bool rising = v.y > 1.2f;
            _rise = Mathf.MoveTowards(_rise, rising ? 1f : 0f, dt * (rising ? 8f : 3f));
            Vector3 flat = new Vector3(v.x, 0f, v.z);
            if (flat.magnitude > 0.3f) _lookDir = flat.normalized;

            _breathPhase += dt * 0.4f * Mathf.PI * 2f;   // C19a G1: 0.5 -> 0.4 Hz (+-4 % radius kept)
            _bobPhase += dt * 0.6f * Mathf.PI * 2f;
            _pulsePhase += dt * 1.3f * Mathf.PI * 2f;

            CloudPose p = _pose;
            float d = Mathf.Max(0f, p.density);
            float sat = Mathf.Min(d, 1f);

            // Scale: radius, shrinks to a point as density -> 0 (sqrt keeps a half-dense cloud at 70 %); breath +-4 %; stretch along the velocity.
            float breath = 1f + 0.04f * Mathf.Sin(_breathPhase);
            float s = Mathf.Max(0.0001f, p.radius * Mathf.Sqrt(sat) * breath * Footprint());
            Vector3 lv = transform.InverseTransformDirection(_vel);
            float k = 0.12f / 4.6f;
            Vector3 stretch = new Vector3(1f + Mathf.Min(Mathf.Abs(lv.x) * k, 0.18f),
                                          1f + Mathf.Min(Mathf.Abs(lv.y) * k, 0.18f) + 0.15f * _rise,
                                          1f + Mathf.Min(Mathf.Abs(lv.z) * k, 0.18f));
            _cloud.localScale = stretch * s;
            _cloud.localPosition = new Vector3(0f, CenterY + p.lift, 0f);

            // Body shape trails the velocity (-v * 0.04, clamped 0.2 m), in the pivot's local units.
            if (_body != null)
            {
                Vector3 trail = Vector3.ClampMagnitude(-lv * 0.04f, 0.2f) / Mathf.Max(s, 0.3f);
                var sh = _body.shape; sh.position = _bodyShapePos + trail;
            }
            if (_wisps != null)
            {
                // rising doubles the wisp rate and moves their source below the cloud (a tail)
                var sh = _wisps.shape; sh.position = _wispShapePos + Vector3.down * (0.2f * _rise);
                var em = _wisps.emission; em.rateOverTime = _wispsRate * d * (1f + _rise);
            }

            if (p.swirl > 1.02f) { ClampLife(_body); ClampLife(_wisps); ClampLife(_motes); }

            // Core: pulse +-12 % at 1.3 Hz, intensity x core.
            if (_core != null && _coreR != null)
            {
                float pulse = 1f + 0.12f * Mathf.Sin(_pulsePhase);
                _core.localScale = Vector3.one * (0.45f * pulse);
                float ci = Mathf.Max(0f, p.core) * sat;
                _coreR.GetPropertyBlock(_mpb);
                _mpb.SetColor(BaseColorId, new Color(_coreBase.r * ci, _coreBase.g * ci, _coreBase.b * ci, ci));
                _coreR.SetPropertyBlock(_mpb);
                _coreR.enabled = ci > 0.002f;
            }
        }

        /// <summary>E2: minimum on-screen footprint. At the gameplay camera distance (~8.2 m) this is 1; farther cameras (the establishing glide) grow the cloud up to x1.5 so it never shrinks below about the same pixel width.</summary>
        private float Footprint()
        {
            var cam = Camera.main;
            if (cam == null || _cloud == null) return 1f;
            float dist = Vector3.Distance(cam.transform.position, _cloud.position);
            return Mathf.Clamp(dist / 8.5f, 1f, 1.5f);
        }

        /// <summary>C14: while the cloud implodes, cap every live particle's remaining lifetime (it only ever shrinks, so nothing outlives 220 ms).</summary>
        private void ClampLife(ParticleSystem ps)
        {
            if (ps == null) return;
            int n = ps.particleCount;
            if (n == 0) return;
            if (_buf.Length < n) _buf = new ParticleSystem.Particle[n + 64];
            int got = ps.GetParticles(_buf);
            bool dirty = false;
            for (int i = 0; i < got; i++)
                if (_buf[i].remainingLifetime > ImplodeMaxLife) { _buf[i].remainingLifetime = ImplodeMaxLife; dirty = true; }
            if (dirty) ps.SetParticles(_buf, got);
        }

        /// <summary>Total live particles under this visual (budget check: 90).</summary>
        public int AliveParticles()
        {
            int n = 0;
            foreach (var ps in GetComponentsInChildren<ParticleSystem>(true)) n += ps.particleCount;
            return n;
        }

        /// <summary>CHARACTER_PLAN 2.3: cloud centre + 0.12 up + 0.18 along the look direction, slow bob (+-0.03 m at 0.6 Hz), facing the camera, yawed toward the look direction (up to 25 deg).</summary>
        public EyeAnchor GetEyeAnchor()
        {
            Init();
            Vector3 centre = _cloud != null ? _cloud.position : transform.position + Vector3.up * CenterY;
            Vector3 look = _lookDir.sqrMagnitude > 0.01f ? _lookDir : Vector3.forward;
            Vector3 pos = centre + Vector3.up * (0.12f + 0.03f * Mathf.Sin(_bobPhase)) + look * 0.18f;
            var cam = Camera.main;
            Vector3 toCam = cam != null ? -cam.transform.forward : Vector3.back;
            Vector3 up = cam != null ? cam.transform.up : Vector3.up;
            Quaternion facing = Quaternion.LookRotation(toCam, up);
            Vector3 flatToCam = new Vector3(toCam.x, 0f, toCam.z);
            if (flatToCam.sqrMagnitude > 1e-4f)
            {
                float want = Vector3.SignedAngle(flatToCam.normalized, look, Vector3.up);
                facing = Quaternion.AngleAxis(Mathf.Clamp(want, -25f, 25f), Vector3.up) * facing;
            }
            return new EyeAnchor { position = pos, rotation = facing, spacing = 0.22f, size = 1.25f, rimAlpha = 0.5f, color = Color.white, billboard = true, look = look };
        }
    }
}
