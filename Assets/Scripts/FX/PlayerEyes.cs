using System;
using UnityEngine;
using UnityEngine.Rendering;
using Stateless.Player;

namespace Stateless.FX
{
    public enum EyeExpression { Squint, Wide, GlanceLeft, GlanceRight, Blink }

    /// <summary>
    /// The one pair of eyes of the whole game (CHARACTER_PLAN 2.3, 5.5). Child `Eyes` of the Player root, never under a Visual_* root, so it lives
    /// through every form and every morph. Two quads (EyeL / EyeR) drawn by Stateless/PlayerEyes.
    ///
    /// Every LateUpdate (order 200, after the animator and the form visuals) it blends the three form anchors by <see cref="EyesPose.w"/>, runs look,
    /// blink and the expressions, and writes the quad transforms and shader properties. During a morph the track's w / open / size / glow win:
    /// blink, glances and expressions are cancelled and their leftover is blended out over 40 ms, so nothing pops.
    /// Quads are oriented per rendering camera (the Gas pair faces the camera, the Liquid pair leans 35 % toward it), so strip cameras get a correct view too.
    /// </summary>
    [DefaultExecutionOrder(200)]
    public class PlayerEyes : MonoBehaviour
    {
        [SerializeField] private Renderer eyeL;
        [SerializeField] private Renderer eyeR;
        [Tooltip("Quad scale at size 1: the shape is 0.62 x 0.78 of the quad, so 0.161 gives the 0.10 x 0.12 m eye of 2.2.")]
        [SerializeField] private float quadScale = 0.161f;
        [Tooltip("HDR multiplier of the eye colour in Gas (the cloud core is very bright).")]
        [SerializeField] private float gasBoost = 2.2f;

        private static readonly int OpenId = Shader.PropertyToID("_Open");
        private static readonly int GlowId = Shader.PropertyToID("_Glow");
        private static readonly int OffsetId = Shader.PropertyToID("_Offset");
        private static readonly int RimAlphaId = Shader.PropertyToID("_RimAlpha");
        private static readonly int RoundId = Shader.PropertyToID("_Round");
        private static readonly int HaloKId = Shader.PropertyToID("_HaloK");
        private static readonly int HaloAId = Shader.PropertyToID("_HaloA");
        private static readonly int FadeId = Shader.PropertyToID("_Fade");
        private static readonly int EyeColorId = Shader.PropertyToID("_EyeColor");

        public Renderer EyeLRenderer => eyeL;
        public Renderer EyeRRenderer => eyeR;
        public EyesPose Pose => _pose;
        /// <summary>What was written to the shader this frame.</summary>
        public float CurrentOpen { get; private set; } = 1f;
        public float CurrentGlow { get; private set; } = 1f;
        public float CurrentSize { get; private set; } = 1f;
        public Vector3 CurrentWeights => _pose.w;
        public Vector3 Centre { get; private set; }
        public Vector3 Normal { get; private set; } = Vector3.forward;
        public Vector3 LookDirection => _look;
        /// <summary>Number of blinks started so far (a double blink counts twice).</summary>
        public int BlinkCount { get; private set; }
        /// <summary>Strips only: hides both quads (shows the bare visor).</summary>
        public bool DebugHide { get; set; }

        private Func<EyeAnchor> _solid, _liquid, _gas;
        private EyesPose _pose = new EyesPose { w = new Vector3(1, 0, 0), open = 1f, size = 1f, glow = 1f };

        private PlayerMotor _motor;
        private PlayerMorph _morph;
        private LiquidVisual _liquidVisual;
        private MaterialPropertyBlock _mpb;
        private Color _baseColor = new Color(0.04f, 0.78f, 1f, 1f) * 3f;
        private bool _colorRead;

        private Vector3 _look = Vector3.forward;
        private float _idleTime;

        // blink
        private float _nextBlink = 3.5f;
        // C20: the first blink after a spawn / state change comes 1.2-2.5 s after the morph ends (a 3 s idle window always contains one); later gaps stay 2.8-5.5 s.
        private const float FirstBlinkMin = 1.2f, FirstBlinkMax = 2.5f;
        private bool _blinkArmed;
        private float _blinkT = -1f;       // < 0: no blink; seconds into the running blink
        private bool _blinkDouble, _blinkSecond;
        private float _gapT = -1f;          // gap between the two blinks of a double blink
        private const float BlinkClose = 0.06f, BlinkHold = 0.04f, BlinkOpen = 0.09f, BlinkMin = 0.05f;

        // timed expressions (one at a time, the newest wins)
        private EyeExpression _expr; private float _exprT = -1f, _exprDur, _exprHold;
        private float _glanceNext = 5f, _glanceQueuedT = -1f;
        private float _glance;              // smoothed sideways shift, metres (+ = viewer's right)
        private float _turn;                // smoothed sideways shift from turning, metres
        private float _behav = 1f;          // leftover of blink / expression openness while a morph takes over

        // cached anchors for the per-camera layout
        private EyeAnchor _aS, _aL, _aG;
        private float _spacing, _rim;
        private Camera _layoutCam;
        private bool _hasLayout;

        private void Awake()
        {
            _mpb = new MaterialPropertyBlock();
            _motor = GetComponentInParent<PlayerMotor>();
            _morph = GetComponentInParent<PlayerMorph>();
            var root = transform.parent != null ? transform.parent : transform;
            _liquidVisual = root.GetComponentInChildren<LiquidVisual>(true);
            _nextBlink = UnityEngine.Random.Range(FirstBlinkMin, FirstBlinkMax);
        }

        private void OnEnable()
        {
            RenderPipelineManager.beginCameraRendering += OnBeginCamera;
            if (_liquidVisual != null) _liquidVisual.Blorped += OnBlorp;
            if (_motor != null) _motor.Landed += OnLanded;
        }

        private void OnDisable()
        {
            RenderPipelineManager.beginCameraRendering -= OnBeginCamera;
            if (_liquidVisual != null) _liquidVisual.Blorped -= OnBlorp;
            if (_motor != null) _motor.Landed -= OnLanded;
        }

        // ------------------------------------------------------------------ public API
        /// <summary>The track (or rest) values of this frame; stored, used by the next LateUpdate.</summary>
        public void Apply(in EyesPose p) { _pose = p; }

        public void SetAnchors(Func<EyeAnchor> solid, Func<EyeAnchor> liquid, Func<EyeAnchor> gas) { _solid = solid; _liquid = liquid; _gas = gas; }

        /// <summary>One-shot expression with the 2.3 timings (Squint 180 ms, Wide 150 ms, glances 400 ms, Blink 190 ms). Ignored while a morph runs.</summary>
        public void Express(EyeExpression e) { Express(e, 0f); }

        /// <summary>Holds the expression for <paramref name="holdSeconds"/> (strips and tests); 0 = the normal duration.</summary>
        public void Express(EyeExpression e, float holdSeconds)
        {
            if (MorphRunning) return;
            if (e == EyeExpression.Blink) { StartBlink(false, holdSeconds); return; }
            _expr = e; _exprT = 0f; _exprHold = holdSeconds;
            _exprDur = e == EyeExpression.Squint ? 0.18f : e == EyeExpression.Wide ? 0.15f : 0.4f;
        }

        public void ClearExpression() { _exprT = -1f; _blinkT = -1f; _gapT = -1f; _blinkHold = 0f; }

        private bool MorphRunning => _morph != null && _morph.Current != MorphId.None;

        private void OnBlorp() { Express(EyeExpression.Blink); }
        private void OnLanded(float impact) { if (impact > 6f) Express(EyeExpression.Wide); }

        // ------------------------------------------------------------------ blink
        private float _blinkHold;
        private void StartBlink(bool second, float holdSeconds)
        {
            _blinkT = 0f; _blinkSecond = second; _blinkHold = holdSeconds;
            if (!second) _blinkDouble = holdSeconds <= 0f && UnityEngine.Random.value < 0.15f;
            BlinkCount++;
        }

        /// <summary>1 -> 0.05 -> 1 over close / hold / open.</summary>
        private float BlinkFactor(float t)
        {
            if (t < BlinkClose) return Mathf.Lerp(1f, BlinkMin, Smooth(t / BlinkClose));
            t -= BlinkClose;
            if (t < BlinkHold + _blinkHold) return BlinkMin;
            t -= BlinkHold + _blinkHold;
            if (t < BlinkOpen) return Mathf.Lerp(BlinkMin, 1f, Smooth(t / BlinkOpen));
            return 1f;
        }

        private static float Smooth(float x) { x = Mathf.Clamp01(x); return x * x * (3f - 2f * x); }

        // ------------------------------------------------------------------ frame
        private void ReadMaterialColor()
        {
            _colorRead = true;
            if (eyeL != null && eyeL.sharedMaterial != null && eyeL.sharedMaterial.HasProperty(EyeColorId)) _baseColor = eyeL.sharedMaterial.GetColor(EyeColorId);
            _baseColor.a = 1f;
        }

        private void LateUpdate()
        {
            if (eyeL == null || eyeR == null) return;
            if (!_colorRead) ReadMaterialColor();
            float dt = Mathf.Min(Time.deltaTime, 0.1f);
            Vector3 w = _pose.w;
            float ws = Mathf.Max(w.x + w.y + w.z, 1e-4f);
            w /= ws;

            // ---- look direction: input first, then velocity above 0.3 m/s, else the last one
            Vector3 vel = _motor != null ? _motor.Velocity : Vector3.zero;
            Vector2 mi = _motor != null ? _motor.MoveInput : Vector2.zero;
            Vector3 flat = new Vector3(vel.x, 0f, vel.z);
            if (mi.sqrMagnitude > 0.04f) _look = new Vector3(mi.x, 0f, mi.y).normalized;
            else if (flat.magnitude > 0.3f) _look = flat.normalized;
            float speed = flat.magnitude;
            bool still = speed < 0.3f && mi.sqrMagnitude < 0.04f;
            _idleTime = still && w.x > 0.99f ? _idleTime + dt : 0f;

            bool morphing = MorphRunning;

            // ---- behaviours (blink, expressions, glances); a running morph cancels them and the track wins
            float behav = 1f;
            float glanceTarget = 0f;
            if (morphing)
            {
                _blinkT = -1f; _gapT = -1f; _exprT = -1f; _glanceQueuedT = -1f;
                if (!_blinkArmed) { _nextBlink = UnityEngine.Random.Range(FirstBlinkMin, FirstBlinkMax); _blinkArmed = true; }   // C20: re-arm the short first interval for every morph
                _behav = Mathf.MoveTowards(_behav, 1f, dt / 0.04f);
                behav = _behav;
            }
            else
            {
                _blinkArmed = false;
                // blink scheduling
                _nextBlink -= dt;
                if (_blinkT < 0f && _gapT < 0f && _nextBlink <= 0f)
                {
                    StartBlink(false, 0f);
                    _nextBlink = UnityEngine.Random.Range(2.8f, 5.5f);
                }
                if (_blinkT >= 0f)
                {
                    _blinkT += dt;
                    float total = BlinkClose + BlinkHold + _blinkHold + BlinkOpen;
                    if (_blinkT >= total)
                    {
                        _blinkT = -1f;
                        if (_blinkDouble && !_blinkSecond) _gapT = 0f;
                    }
                }
                if (_gapT >= 0f)
                {
                    _gapT += dt;
                    if (_gapT >= 0.12f) { _gapT = -1f; StartBlink(true, 0f); }
                }
                if (_blinkT >= 0f) behav *= BlinkFactor(_blinkT);

                // expressions
                if (_exprT >= 0f)
                {
                    _exprT += dt;
                    float dur = _exprDur + _exprHold;
                    float env = Smooth(_exprT / 0.03f) * (1f - Smooth((_exprT - dur) / 0.05f));
                    if (_exprT > dur + 0.05f) { _exprT = -1f; env = 0f; }
                    switch (_expr)
                    {
                        case EyeExpression.Squint: behav *= Mathf.Lerp(1f, 0.5f, env); break;
                        case EyeExpression.Wide: behav *= Mathf.Lerp(1f, 1.3f, env); break;
                        case EyeExpression.GlanceLeft: glanceTarget = -0.02f * env; break;
                        case EyeExpression.GlanceRight: glanceTarget = 0.02f * env; break;
                    }
                }

                // Solid idle glances: left 0.4 s, right 0.4 s, every 4-7 s once idle for 3 s
                if (_idleTime > 3f)
                {
                    _glanceNext -= dt;
                    if (_glanceNext <= 0f && _exprT < 0f)
                    {
                        Express(EyeExpression.GlanceLeft);
                        _glanceQueuedT = 0.4f;
                        _glanceNext = UnityEngine.Random.Range(4f, 7f);
                    }
                }
                if (_glanceQueuedT >= 0f)
                {
                    _glanceQueuedT -= dt;
                    if (_glanceQueuedT < 0f) { _glanceQueuedT = -1f; Express(EyeExpression.GlanceRight); }
                }
                _behav = behav;
            }
            _glance = Mathf.Lerp(_glance, glanceTarget, 1f - Mathf.Exp(-30f * dt));

            // Liquid at more than 9 m/s: squint 0.7 (wind)
            float wind = morphing ? 0f : Mathf.Clamp01((speed - 9f) / 1.5f) * w.y;
            behav *= Mathf.Lerp(1f, 0.7f, wind);

            float open = _pose.open * behav;
            float glow = _pose.glow;
            float size = _pose.size;

            // ---- anchors
            if (w.x > 0.0005f && _solid != null) _aS = _solid();
            if (w.y > 0.0005f && _liquid != null) _aL = _liquid();
            if (w.z > 0.0005f && _gas != null) _aG = _gas();
            Vector3 aw = w;
            if (_solid == null) aw.x = 0f;
            if (_liquid == null) aw.y = 0f;
            if (_gas == null) aw.z = 0f;
            float asum = aw.x + aw.y + aw.z;
            if (asum < 1e-4f)
            {
                eyeL.enabled = eyeR.enabled = false;
                return;
            }
            _aw = aw / asum;

            // Solid: the eyes lead a turn by up to 2 cm (the body already faces the look direction), plus the idle glance.
            float turnTarget = 0f;
            if (_aw.x > 0.01f)
            {
                var n = _aS.rotation * Vector3.forward; var u = _aS.rotation * Vector3.up;
                Vector3 right = Vector3.Cross(n, u);
                turnTarget = Mathf.Clamp(Vector3.Dot(_look, right) * 0.05f, -0.02f, 0.02f);
            }
            _turn = Mathf.Lerp(_turn, turnTarget, 1f - Mathf.Exp(-20f * dt));
            _solidShift = (_turn + _glance) * _aw.x;

            // per-form constants
            _spacing = _aw.x * _aS.spacing + _aw.y * _aL.spacing + _aw.z * _aG.spacing;
            _rim = _aw.x * _aS.rimAlpha + _aw.y * _aL.rimAlpha + _aw.z * _aG.rimAlpha;
            _size = size; _open = open; _glow = glow;
            _boost = Mathf.Lerp(1f, gasBoost, _aw.z);

            var cam = Camera.main;
            _layoutCam = cam;
            Layout(cam);
            _hasLayout = true;
        }

        private Vector3 _aw;
        private float _solidShift, _size, _open, _glow, _boost, _round = 0.45f, _haloK = 6f, _haloA = 0.35f, _fade = 1f;

        private void OnBeginCamera(ScriptableRenderContext ctx, Camera cam)
        {
            if (!_hasLayout || cam == null || cam == _layoutCam || cam.cameraType != CameraType.Game) return;
            Layout(cam);
            _layoutCam = cam;   // the next real camera (the game camera) recomputes through LateUpdate anyway
        }

        /// <summary>Blends the three anchors for one camera and writes quads and shader properties.</summary>
        private void Layout(Camera cam)
        {
            Vector3 camFwd = cam != null ? cam.transform.forward : Vector3.forward;
            Vector3 camUp = cam != null ? cam.transform.up : Vector3.up;
            Vector3 camPos = cam != null ? cam.transform.position : transform.position - Vector3.forward * 5f;
            Vector3 w = _aw;

            Vector3 pos = Vector3.zero, nrm = Vector3.zero, upv = Vector3.zero;
            if (w.x > 0f)
            {
                pos += w.x * _aS.position;
                nrm += w.x * (_aS.rotation * Vector3.forward);
                upv += w.x * (_aS.rotation * Vector3.up);
            }
            if (w.y > 0f)
            {
                Vector3 n = _aL.rotation * Vector3.forward;
                Vector3 toCam = (camPos - _aL.position).normalized;
                n = Vector3.Slerp(n, toCam, 0.35f).normalized;                       // 2.3: slerped 35 % toward the camera
                Vector3 u = _aL.rotation * Vector3.up;
                u = (u - n * Vector3.Dot(u, n)).normalized;
                if (u.sqrMagnitude < 0.5f) u = camUp;
                pos += w.y * _aL.position; nrm += w.y * n; upv += w.y * u;
            }
            if (w.z > 0f)
            {
                Vector3 toCam = -camFwd;
                Quaternion facing = Quaternion.LookRotation(toCam, camUp);
                if (_aG.billboard)
                {
                    Vector3 look = _aG.look.sqrMagnitude > 0.01f ? _aG.look : Vector3.forward;
                    Vector3 flatToCam = new Vector3(toCam.x, 0f, toCam.z);
                    if (flatToCam.sqrMagnitude > 1e-4f)
                    {
                        float want = Vector3.SignedAngle(flatToCam.normalized, look, Vector3.up);
                        facing = Quaternion.AngleAxis(Mathf.Clamp(want, -25f, 25f), Vector3.up) * facing;
                    }
                }
                else facing = _aG.rotation;
                pos += w.z * _aG.position; nrm += w.z * (facing * Vector3.forward); upv += w.z * (facing * Vector3.up);
            }
            Vector3 normal = nrm.sqrMagnitude > 1e-6f ? nrm.normalized : Vector3.forward;
            Vector3 up = upv - normal * Vector3.Dot(upv, normal);
            up = up.sqrMagnitude > 1e-6f ? up.normalized : Vector3.up;
            Vector3 right = Vector3.Cross(normal, up);   // viewer's right when looking at the eye plane from its outside
            Quaternion rot = Quaternion.LookRotation(-normal, up);   // quad front faces +normal, uv.x grows toward `right`

            Normal = normal;
            Vector3 centre = pos + right * _solidShift;
            Centre = centre;
            float half = _spacing * 0.5f;
            // C19a E1: Gas eyes are 0.6x (they were huge square slabs); Solid keeps size 1.
            float s = quadScale * _size * Mathf.Lerp(1f, 0.78f, w.z);   // C20: 0.6 -> 0.78 (eyes were ~7 px wide at gameplay distance; target >= 9 px)
            // C19a E1: rounder corners (Solid 0.45 approved, Liquid 0.55, Gas 0.8 = soft pill) and a softer, weaker halo in Gas.
            _round = w.x * 0.45f + w.y * 0.55f + w.z * 0.8f;
            _haloK = w.x * 6f + w.y * 6f + w.z * 3.5f;
            _haloA = w.x * 0.35f + w.y * 0.35f + w.z * 0.22f;
            // C19a E2: Solid head turn (idle fidget): fade the eyes out by the visor's horizontal facing angle to the camera
            // (cos 0.5 = 60 deg full, cos 0.25 = 75 deg gone), so the flat quads never stick out past the glass silhouette.
            _fade = 1f;
            if (w.x > 0f && cam != null)
            {
                Vector3 f = new Vector3(normal.x, 0f, normal.z);
                Vector3 c = new Vector3(camPos.x - pos.x, 0f, camPos.z - pos.z);
                if (f.sqrMagnitude > 1e-6f && c.sqrMagnitude > 1e-6f)
                {
                    float vis = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.25f, 0.5f, Vector3.Dot(f.normalized, c.normalized)));
                    _fade = Mathf.Lerp(1f, vis, w.x);
                }
            }

            // shape offset (look) inside the quad for Liquid and Gas: 10 % of the eye width toward the look direction
            float slide = (w.y + w.z) * 0.12f;
            Vector2 off = new Vector2(Vector3.Dot(_look, right), Vector3.Dot(_look, up)) * slide;

            Write(eyeL, centre + right * half, rot, s, off);
            Write(eyeR, centre - right * half, rot, s, off);
            CurrentOpen = _open; CurrentGlow = _glow; CurrentSize = _size;
        }

        private void Write(Renderer r, Vector3 position, Quaternion rot, float scale, Vector2 off)
        {
            var t = r.transform;
            t.SetPositionAndRotation(position, rot);
            t.localScale = new Vector3(scale, scale, scale) / Mathf.Max(0.0001f, t.parent != null ? t.parent.lossyScale.x : 1f);
            r.enabled = _glow > 0.003f && !DebugHide;
            r.GetPropertyBlock(_mpb);
            _mpb.SetFloat(OpenId, _open);
            _mpb.SetFloat(GlowId, _glow);
            _mpb.SetVector(OffsetId, new Vector4(off.x, off.y, 0f, 0f));
            _mpb.SetFloat(RimAlphaId, _rim);
            _mpb.SetFloat(RoundId, _round);
            _mpb.SetFloat(HaloKId, _haloK);
            _mpb.SetFloat(HaloAId, _haloA);
            _mpb.SetFloat(FadeId, _fade);
            _mpb.SetColor(EyeColorId, new Color(_baseColor.r * _boost, _baseColor.g * _boost, _baseColor.b * _boost, 1f));
            r.SetPropertyBlock(_mpb);
        }
    }
}
