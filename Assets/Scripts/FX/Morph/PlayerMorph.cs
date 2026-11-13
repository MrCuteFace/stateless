using System;
using UnityEngine;
using Stateless.Cameras;
using Stateless.Player;

namespace Stateless.FX
{
    /// <summary>
    /// Orchestrates the 300 ms form changes (CHARACTER_PLAN 3, 5.1, 5.4). The only code that activates or deactivates Visual_Solid / Liquid / Gas
    /// while it is on the Player. Gameplay switches instantly; this class only decides what is on screen.
    /// Every frame it computes one <see cref="MorphFrame"/> from <see cref="MorphTracks"/> (no state in the visuals) and applies it.
    /// A switch during a morph snapshots the applied frame, restarts the right track part-way (3.7) and blends for 60 ms, so nothing pops.
    /// </summary>
    [DefaultExecutionOrder(90)]
    public class PlayerMorph : MonoBehaviour
    {
        public const float InterruptBlendSeconds = 0.06f;
        public const float ClipLengthMs = 300f;   // Robot@Morph_* clips are 10 frames (9 intervals) at 30 fps = 0.30 s as imported (C12)

        [SerializeField] private RobotFormVisual robot;
        [SerializeField] private LiquidVisual liquid;
        [SerializeField] private GasCloudVisual gas;
        [Tooltip("The existing StateTransitionFx particle system; used for the crude Burst events until MorphParticles (C09) exists.")]
        [SerializeField] private ParticleSystem burst;
        [Tooltip("C09: the seven pooled morph particle systems; when set it replaces the crude burst stand-ins.")]
        [SerializeField] private MorphParticles particles;
        [Tooltip("C16: the one PlayerEyes object (child Eyes of the Player root); fed from AppliedFrame.eyes every frame.")]
        [SerializeField] private PlayerEyes eyes;

        public bool IsMorphing => _running && _id != MorphId.Death && _id != MorphId.Reform;
        public MorphId Current => _running ? _id : MorphId.None;
        public float Progress => _running ? Mathf.Clamp01(_t / MorphTracks.Duration(_id)) : 0f;
        public MorphFrame AppliedFrame => _applied;
        /// <summary>Strips and debugging only.</summary>
        public float TimeScale { get; set; } = 1f;
        public MatterState Target => _target;
        public bool IsHidden => _deadHidden;
        public event Action<MorphId> MorphStarted, MorphFinished;

        private PlayerStateMachine _machine;
        private PlayerRespawn _respawn;
        private PlayerMotor _motor;
        private StateTransitionFx _fx;
        private FollowCamera _cam;

        private MatterState _target = MatterState.Solid;
        private MatterState _form = MatterState.Solid;      // form that Death / Reform act on
        private MorphId _id = MorphId.None;
        private bool _running, _deadHidden, _forced, _blend, _inited;
        private float _t, _tau, _blendDur = InterruptBlendSeconds;                              // seconds into the running track / since it started (for the blend)
        private Color _accent;
        private MorphFrame _snapshot, _applied;
        private System.Collections.Generic.IReadOnlyList<MorphEvent> _events;
        private int _nextEvent;

        private void Awake()
        {
            _machine = GetComponent<PlayerStateMachine>();
            _respawn = GetComponent<PlayerRespawn>();
            _motor = GetComponent<PlayerMotor>();
            _fx = GetComponent<StateTransitionFx>();
            _machine.ExternalVisualControl = true;
            _target = _machine.CurrentState;
            _applied = MorphTracks.Rest(_target);
            if (eyes != null) eyes.SetAnchors(robot != null ? (System.Func<EyeAnchor>)robot.GetEyeAnchor : null, liquid != null ? (System.Func<EyeAnchor>)liquid.GetEyeAnchor : null, gas != null ? (System.Func<EyeAnchor>)gas.GetEyeAnchor : null);
        }

        private void OnEnable()
        {
            if (_machine == null) Awake();
            _machine.ExternalVisualControl = true;
            _machine.StateChangedDetailed += OnShift;
            if (_respawn != null) { _respawn.Died += OnDied; _respawn.Respawned += OnRespawned; }
            if (!_inited) { _inited = true; SnapTo(_machine.CurrentState); }
        }

        private void OnDisable()
        {
            if (_machine != null) _machine.StateChangedDetailed -= OnShift;
            if (_respawn != null) { _respawn.Died -= OnDied; _respawn.Respawned -= OnRespawned; }
        }

        // ------------------------------------------------------------------ public API
        /// <summary>No morph: rest frame of <paramref name="s"/>, roots set.</summary>
        public void SnapTo(MatterState s)
        {
            _running = false; _deadHidden = false; _blend = false;
            _target = s; _form = s; _id = MorphId.None;
            _applied = MorphTracks.Rest(s);
            ApplyFrame(_applied);
        }

        public void PlayDeath()
        {
            _form = _target;
            _deadHidden = false;
            StartTrack(MorphId.Death, 0f, default, false, interrupt: _running);
        }

        public void PlayReform()
        {
            _form = _target;
            _deadHidden = false;
            StartTrack(MorphId.Reform, 0f, default, false, interrupt: false);
        }

        // ------------------------------------------------------------------ events from gameplay
        private void OnShift(MatterState prev, MatterState next, bool forced)
        {
            if (_respawn != null && _respawn.IsDying)
            {
                // 3.8: while dying, state changes do not start morphs; the target follows and everything stays hidden.
                _target = next; _form = next;
                return;
            }
            var id = MorphTracks.IdFor(prev, next);
            if (id == MorphId.None) { SnapTo(next); return; }

            Color accent = forced ? StateTransitionFx.ShiftColor(next, true) : default;
            bool interrupt = _running;
            _target = next;
            float u0 = 0f;
            _snapshot = _applied;
            if (interrupt) u0 = MorphTracks.FindStart(id, _snapshot, prev, next);
            StartTrack(id, u0, accent, forced, interrupt);
        }

        private void OnDied(string message) { PlayDeath(); }
        private void OnRespawned() { PlayReform(); }

        // ------------------------------------------------------------------ track running
        private void StartTrack(MorphId id, float u0, Color accent, bool forced, bool interrupt)
        {
            if (interrupt || id == MorphId.Death) _snapshot = _applied;
            _id = id; _accent = accent; _forced = forced;
            _blend = interrupt;
            _tau = 0f;
            _blendDur = InterruptBlendSeconds;
            if (interrupt && id != MorphId.Death && id != MorphId.Reform)
            {
                // C15: when the track's first frame is far from the snapshot (e.g. L->S interrupted at 60 ms by S->G: the robot is still absent but the S->G
                // track starts with a fully present robot), the 60 ms blend would pop a whole form in/out (0.9 in 3.6 frames). The blend is stretched up to
                // 180 ms in proportion to the worst presence mismatch above 0.3; small mismatches keep the 60 ms of 3.7.
                var first = MorphTracks.Evaluate(id, u0, accent);
                float mis = 0f;
                foreach (MatterState m in new[] { MatterState.Solid, MatterState.Liquid, MatterState.Gas })
                    mis = Mathf.Max(mis, Mathf.Abs(first.PresenceOf(m) - _snapshot.PresenceOf(m)));
                mis = Mathf.Max(mis, (first.eyes.w - _snapshot.eyes.w).magnitude);   // the eyes must not hop between anchors either
                _blendDur = InterruptBlendSeconds + 0.12f * Mathf.Clamp01((mis - 0.3f) / 0.7f);
            }
            _t = u0 * MorphTracks.Duration(id);
            _running = true;
            _events = MorphTracks.Events(id);
            _nextEvent = 0;
            float startMs = _t * 1000f;

            // 3.7 step 6: events before u0 are skipped, except `always` ones; the clip is restarted at the mapped time.
            MorphEvent? clip = null;
            while (_nextEvent < _events.Count && _events[_nextEvent].timeMs < startMs)
            {
                var e = _events[_nextEvent++];
                if (e.kind == MorphEventKind.Clip) clip = e;
                else if (e.always) Fire(e, 0f);
            }
            if (clip.HasValue)
            {
                var c = clip.Value;
                float norm = c.b + (startMs - c.timeMs) / ClipLengthMs;
                if (RobotClipApplies()) robot.PlayClip(_id, norm, InterruptBlendSeconds);
            }

            _applied = interrupt ? _snapshot : Compose(MorphTracks.Evaluate(id, u0, accent));
            ApplyFrame(_applied);
            ProcessEvents(startMs);
            MorphStarted?.Invoke(id);
        }

        private void Update()
        {
            if (!_running) return;
            float dt = Time.deltaTime * TimeScale;
            _t += dt; _tau += dt;
            float dur = MorphTracks.Duration(_id);
            if (_t >= dur) { Finish(); return; }

            ProcessEvents(_t * 1000f);
            var f = Compose(MorphTracks.Evaluate(_id, _t / dur, _accent));
            if (_blend && _tau < _blendDur)
            {
                float k = _tau / _blendDur; k = k * k * (3f - 2f * k);
                f = MorphFrame.Lerp(_snapshot, f, k);
            }
            _applied = f;
            ApplyFrame(f);
        }

        private void Finish()
        {
            ProcessEvents(MorphTracks.Duration(_id) * 1000f + 1f);
            var id = _id;
            _running = false; _blend = false; _id = MorphId.None;
            if (id == MorphId.Death) { _deadHidden = true; _applied = MorphTracks.Hidden(); }
            else _applied = MorphTracks.Rest(_target);
            ApplyFrame(_applied);
            if (id == MorphId.SolidToLiquid && liquid != null) liquid.KickSpring(new Vector3(0f, -1.5f, 0f));
            MorphFinished?.Invoke(id);
        }

        /// <summary>Death and Reform act on one form only: pick that form's section, hide the rest, keep the eyes at the form's anchor.</summary>
        private MorphFrame Compose(MorphFrame f)
        {
            if (_id != MorphId.Death && _id != MorphId.Reform) return f;
            var h = MorphTracks.Hidden();
            switch (_form)
            {
                case MatterState.Solid: h.robot = f.robot; break;
                case MatterState.Liquid: h.blob = f.blob; break;
                default: h.cloud = f.cloud; break;
            }
            h.eyes = f.eyes;
            h.eyes.w = MorphTracks.UnitOf(_form);
            h.eyes.size = MorphTracks.EyeSizeOf(_form);
            return h;
        }

        // ------------------------------------------------------------------ applying
        private bool RobotClipApplies() => robot != null && (_id != MorphId.Reform || _form == MatterState.Solid);

        private void ApplyFrame(in MorphFrame f)
        {
            SetRoots(f);
            if (robot != null) robot.Apply(f.robot);
            if (liquid != null) liquid.ApplyMorph(f.blob);
            if (gas != null) gas.Apply(f.cloud);
            if (eyes != null) eyes.Apply(f.eyes);
        }

        private void SetRoots(in MorphFrame f)
        {
            bool solidOn = !_deadHidden && (f.robot.presence > 0.001f || (_target == MatterState.Solid && robot != null && robot.UsesMorphShader));
            bool liquidOn = !_deadHidden && (f.blob.presence > 0.001f || _target == MatterState.Liquid);
            bool gasOn = !_deadHidden && (f.cloud.presence > 0.001f || _target == MatterState.Gas);
            if (robot == null) solidOn = !_deadHidden && (f.robot.presence > 0.001f || _target == MatterState.Solid);
            Toggle(robot != null ? robot.gameObject : null, solidOn);
            Toggle(liquid != null ? liquid.gameObject : null, liquidOn);
            Toggle(gas != null ? gas.gameObject : null, gasOn);
        }

        private static void Toggle(GameObject go, bool on)
        {
            if (go != null && go.activeSelf != on) go.SetActive(on);
        }

        // ------------------------------------------------------------------ events
        private void ProcessEvents(float elapsedMs)
        {
            while (_events != null && _nextEvent < _events.Count && _events[_nextEvent].timeMs <= elapsedMs)
                Fire(_events[_nextEvent++], 0f);
        }

        private Color ShiftColor() => StateTransitionFx.ShiftColor(_target, _forced);

        private void Fire(in MorphEvent e, float unused)
        {
            switch (e.kind)
            {
                case MorphEventKind.Sfx:
                {
                    string id = e.id;
                    if (Array.IndexOf(SfxPlayer.Ids, id) < 0)
                    {
                        // Safety net: an unknown id on a t = 0 beat falls back to the target's shift sound.
                        if (!e.always) return;
                        id = _target == MatterState.Solid ? "shift_solid" : _target == MatterState.Liquid ? "shift_liquid" : "shift_gas";
                    }
                    SfxPlayer.Play(id, transform.position, e.a > 0f ? e.a : 1f);
                    break;
                }
                case MorphEventKind.FovKick:
                    if (_forced) break;   // StateTransitionFx kicks the camera on hazard shifts (5.1)
                    if (_cam == null) _cam = FindFirstObjectByType<FollowCamera>();
                    if (_cam != null) _cam.KickFov(e.a, e.b);
                    break;
                case MorphEventKind.Ring:
                    if (_fx != null) _fx.PlayRing(ShiftColor(), e.a, e.b, e.count / 1000f);
                    break;
                case MorphEventKind.Burst:
                    if (particles != null)
                    {
                        if (e.id == "Dust" && _motor != null && !_motor.IsGrounded) break;
                        particles.Emit(e.id, e.count, ShiftColor(), SteamHeight(e));
                        break;
                    }
                    EmitBurst(e.id, e.count, ShiftColor());
                    break;
                case MorphEventKind.Clip:
                    if (RobotClipApplies()) robot.PlayClip(_id, e.b, e.a);
                    break;
            }
        }

        /// <summary>
        /// C14/C15: steam height. S->G: the dissolve front (feet-up dissolve x robot height, the robot is dissolving from the feet up, so the front is at dissolve x 1.65 m).
        /// L->G: the puddle (0.15 m). Other bursts: -1 = the system's own default.
        /// </summary>
        private float SteamHeight(in MorphEvent e)
        {
            if (e.id != "Steam") return -1f;
            if (_id == MorphId.SolidToGas)
            {
                var f = MorphTracks.Evaluate(_id, Mathf.Clamp01(e.timeMs / (MorphTracks.Duration(_id) * 1000f)), default);
                return Mathf.Clamp(f.robot.dissolve * 1.65f, 0.1f, 1.55f);
            }
            return _id == MorphId.LiquidToGas ? 0.2f : -1f;
        }

        /// <summary>Crude particle stand-ins on the shared FX system until MorphParticles (C09) replaces them.</summary>
        private void EmitBurst(string kind, int count, Color c)
        {
            if (burst == null) return;
            var ep = new ParticleSystem.EmitParams();
            Vector3 feet = transform.position;
            for (int i = 0; i < count; i++)
            {
                Vector3 dir = UnityEngine.Random.onUnitSphere;
                Vector3 pos = feet + Vector3.up * 1.0f;
                Vector3 vel; float life = 0.4f, size = 0.2f; Color col = c;
                switch (kind)
                {
                    case "Droplets":
                        dir.y = Mathf.Abs(dir.y) * 0.3f; vel = dir.normalized * UnityEngine.Random.Range(2f, 3f); size = UnityEngine.Random.Range(0.10f, 0.16f); life = 0.35f; break;
                    case "SplatDrops":
                        pos = feet + Vector3.up * 0.1f; dir.y = 0.1f; vel = dir.normalized * UnityEngine.Random.Range(2f, 3f); size = UnityEngine.Random.Range(0.10f, 0.16f); life = 0.4f; break;
                    case "Steam":
                        pos = feet + Vector3.up * UnityEngine.Random.Range(0.3f, 1.3f) + new Vector3(dir.x, 0, dir.z) * 0.15f;
                        vel = Vector3.up * UnityEngine.Random.Range(1.5f, 3f); size = UnityEngine.Random.Range(0.25f, 0.40f); life = UnityEngine.Random.Range(0.4f, 0.6f); col.a = 0.55f; break;
                    case "Bubbles":
                        pos = feet + Vector3.up * 0.3f + new Vector3(dir.x, 0, dir.z) * 0.25f;
                        vel = Vector3.up * 0.8f; size = UnityEngine.Random.Range(0.10f, 0.18f); life = 0.4f; col = Color.Lerp(Color.white, c, 0.4f); break;
                    case "Rain":
                        pos = feet + Vector3.up * 1.2f + new Vector3(dir.x, 0, dir.z) * 0.25f;
                        vel = Vector3.down * 6f; size = 0.02f; life = 0.22f; break;   // C19a R1: thin
                    case "Dust":
                        pos = feet + Vector3.up * 0.05f; dir.y = 0.1f; vel = dir.normalized * UnityEngine.Random.Range(0.8f, 1.5f); size = UnityEngine.Random.Range(0.16f, 0.24f);
                        life = 0.4f; col = new Color(0.8f, 0.82f, 0.85f, 0.7f);
                        if (_motor != null && !_motor.IsGrounded) continue;
                        break;
                    default: // Sparks
                        dir.y = Mathf.Abs(dir.y) * 0.45f + 0.1f; vel = dir.normalized * UnityEngine.Random.Range(2.5f, 4.5f); size = UnityEngine.Random.Range(0.14f, 0.22f); life = UnityEngine.Random.Range(0.35f, 0.55f); break;
                }
                ep.position = pos; ep.velocity = vel; ep.startLifetime = life; ep.startSize = size; ep.startColor = col;
                burst.Emit(ep, 1);
            }
        }
    }
}
