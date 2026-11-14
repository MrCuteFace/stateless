using UnityEngine;

namespace Stateless.Cameras
{
    /// <summary>
    /// Damped 3/4 follow camera, ported exactly from the three.js prototype's game loop
    /// (prototype/js/main.js:28, 503-511 — not a separate camera file there, it lives
    /// inline in the per-frame step()).
    ///
    /// Two things a naive "add some delay" misses:
    /// 1. The look target is damped independently of the camera position, with its own
    ///    offsets. That second lag is what makes the framing ease instead of snap.
    /// 2. Fixed yaw — the camera never rotates with the player, always looks north (-z).
    ///    Movement input is world-axis for the same reason (see PlayerMotor).
    ///
    /// Damping is frame-rate independent: k = 1 - exp(-damping * dt), not a flat lerp
    /// factor.
    /// </summary>
    public class FollowCamera : MonoBehaviour
    {
        [SerializeField] private Transform target;

        [Header("Offsets (player.js CAM)")]
        // E1: closer and a touch steeper than the T34 rig (8.3 / 7.6, fov 48) so the robot is ~1.4x larger on screen;
        // the look target sits 1 m north of the player so the robot lands just below the vertical centre.
        [SerializeField] private float up = 6.2f;
        [SerializeField] private float back = 5.4f;
        [SerializeField] private float lookAhead = -0.5f;
        [SerializeField] private float lookUp = 0.9f;
        [SerializeField] private float fieldOfView = 48f;

        [Tooltip("Exponential damping rate. player.js uses k = 1 - exp(-4.5 * dt).")]
        [SerializeField] private float damping = 4.5f;

        [Header("Chamber framing (observe before acting)")]
        [Tooltip("While the player is in the south part of a chamber, shift the whole rig this far north (metres) so the far half of the room fits in frame. Eases out as the player moves into the north half. 0 disables.")]
        [SerializeField] private float northBias = 0.7f;
        [Tooltip("E1: optional per-chamber override of northBias (index = ChamberManager.CurrentIndex). Entries < 0 or a missing entry use northBias.")]
        [SerializeField] private float[] chamberNorthBias = new float[0];
        [Tooltip("The look target shifts north by bias * (1 + this), i.e. the rig also pitches a little shallower to reach the far wall.")]
        [SerializeField] private float lookBiasExtra = 0.5f;
        [Tooltip("Extra vertical FOV (degrees) at full bias, so the far half fits without moving the player out of the middle of the frame.")]
        [SerializeField] private float fovBoost = 3f;
        [Tooltip("Fraction of chamber depth (from the south edge) where the bias starts to ease out, and where it reaches zero.")]
        [SerializeField] private Vector2 biasFalloff = new Vector2(0.35f, 0.65f);

        [Header("Isometric Preview (toggle to compare against the 3/4 follow view above)")]
        [Tooltip("ON = classic diagonal isometric (orthographic, 45deg yaw, 35.264deg pitch). OFF = original 3/4 follow view.")]
        [SerializeField] private bool isometricPreview = false;
        [SerializeField] private float isoPitch = 35.264f;
        [SerializeField] private float isoYaw = 45f;
        [SerializeField] private float isoDistance = 11f;
        [SerializeField] private float isoOrthographicSize = 6f;

        [Header("Establishing glide (E2)")]
        [Tooltip("When the player enters a chamber for the first time (not on R reset / respawn), the camera starts from a higher, wider view that frames the whole chamber and eases down into the normal follow pose.")]
        [SerializeField] private bool glideOnFirstEntry = true;
        [SerializeField] private float glideDuration = 1.2f;
        [Tooltip("Seconds the rise from the follow pose to the overview takes (the rest of the duration holds briefly then eases down).")]
        [SerializeField] private float glideRise = 0.25f;
        [SerializeField] private float glideHold = 0.15f;
        [Tooltip("Any movement input blends the glide out over this many seconds.")]
        [SerializeField] private float glideInputBlend = 0.3f;
        [Tooltip("Overview rig relative to the chamber: height = x + depth * y, distance south of the chamber middle = depth * z.")]
        [SerializeField] private Vector3 glideRig = new Vector3(2.0f, 0.40f, 0.75f);
        [SerializeField] private float glideFov = 5f;
        [Tooltip("Where the overview looks, as a fraction of chamber depth north of the chamber middle (negative = south).")]
        [SerializeField] private float glideLookShift = -0.02f;

        /// <summary>Test switch: set false to turn every establishing glide off (the camera then behaves exactly as in E1).</summary>
        public static bool GlideEnabled = true;

        private Camera _cam;
        private Vector3 _lookTarget;
        private Vector3 _followPos;
        private bool _followInit;
        private readonly System.Collections.Generic.HashSet<int> _seen = new System.Collections.Generic.HashSet<int>();
        private Stateless.World.ChamberManager _glideMgr;
        private Stateless.Player.PlayerMotor _glideMotor;
        private bool _glideActive;
        private float _glideT, _glideCut, _glideW;
        private float _glideDepth, _glideCx, _glideMidZ;

        /// <summary>0..1 weight of the overview pose right now (1 = fully the high view). Diagnostic readout.</summary>
        public float GlideWeight => _glideW;
        public bool GlideActive => _glideActive;
        private float _kickDegrees;
        private float _kickDuration;
        private float _kickTime;
        private float _biasFrac;

        /// <summary>Additive FOV offset that eases out to zero over duration.</summary>
        public void KickFov(float degrees, float duration)
        {
            _kickDegrees = degrees;
            _kickDuration = Mathf.Max(0.01f, duration);
            _kickTime = 0f;
        }

        private void Awake()
        {
            _cam = GetComponent<Camera>();
            if (_cam != null)
            {
                _cam.orthographic = isometricPreview;
                if (isometricPreview) _cam.orthographicSize = isoOrthographicSize;
                else _cam.fieldOfView = fieldOfView;
            }
            if (target != null) _lookTarget = target.position + new Vector3(0f, lookUp, lookAhead);
            _followPos = transform.position; _followInit = true;
        }

        private void OnDisable()
        {
            if (_glideMgr != null) _glideMgr.ChamberChanged -= OnChamberChanged;
            _glideMgr = null;
        }

        private void OnChamberChanged(int index)
        {
            if (!_seen.Add(index)) return;   // already been here: no glide
            BeginGlide();
        }

        private void BeginGlide()
        {
            if (!glideOnFirstEntry || !GlideEnabled || isometricPreview) return;
            var mgr = Stateless.World.ChamberManager.Instance;
            if (mgr == null || !mgr.TryGetCurrentFrame(out float cx, out float southZ, out float northZ)) return;
            _glideCx = cx; _glideDepth = Mathf.Max(4f, southZ - northZ); _glideMidZ = (southZ + northZ) * 0.5f;
            _glideActive = true; _glideT = 0f; _glideCut = 0f;
            if (_glideMotor == null && target != null) _glideMotor = target.GetComponentInParent<Stateless.Player.PlayerMotor>();
        }

        private void TrackChambers()
        {
            var mgr = Stateless.World.ChamberManager.Instance;
            if (mgr == _glideMgr) return;
            if (_glideMgr != null) _glideMgr.ChamberChanged -= OnChamberChanged;
            _glideMgr = mgr;
            if (mgr == null) return;
            mgr.ChamberChanged += OnChamberChanged;
            if (_seen.Add(mgr.CurrentIndex)) BeginGlide();   // the chamber the game starts in
        }

        /// <summary>Advances the glide clock and returns the overview weight (0 when idle).</summary>
        private float TickGlide()
        {
            if (!_glideActive) { _glideW = 0f; return 0f; }
            float dt = Time.deltaTime;
            _glideT += dt;
            bool input = _glideMotor != null && _glideMotor.MoveInput.sqrMagnitude > 0.01f;
            if (input) _glideCut += dt / Mathf.Max(0.01f, glideInputBlend);
            if (_glideT >= glideDuration || _glideCut >= 1f) { _glideActive = false; _glideW = 0f; return 0f; }
            float rise = Smooth(_glideT / Mathf.Max(0.01f, glideRise));
            float fall = Smooth((_glideT - glideRise - glideHold) / Mathf.Max(0.01f, glideDuration - glideRise - glideHold));
            float w = rise * (1f - fall) * (1f - Smooth(_glideCut));
            _glideW = w;
            return w;
        }

        private static float Smooth(float t) { t = Mathf.Clamp01(t); return t * t * (3f - 2f * t); }

        private void LateUpdate()
        {
            if (target == null) return;

            float k = 1f - Mathf.Exp(-damping * Time.deltaTime);
            TrackChambers();
            float gw = isometricPreview ? 0f : TickGlide();

            if (_cam != null && !isometricPreview)
            {
                float offset = 0f;
                if (_kickDuration > 0f && _kickTime < _kickDuration)
                {
                    _kickTime += Time.deltaTime;
                    float u = Mathf.Clamp01(_kickTime / _kickDuration);
                    offset = _kickDegrees * (1f - u) * (1f - u);
                }
                _cam.fieldOfView = fieldOfView + offset + fovBoost * _biasFrac + glideFov * gw;
            }

            if (isometricPreview) UpdateIsometric(k);
            else UpdateFollow(k, gw);
        }

        private void UpdateFollow(float k, float gw)
        {
            if (!_followInit) { _followPos = transform.position; _followInit = true; }
            if (_cam != null && _cam.orthographic) _cam.orthographic = false;

            float bias = ComputeNorthBias();
            Vector3 desiredPos = target.position + new Vector3(0f, up, back - bias);
            _followPos = Vector3.Lerp(_followPos, desiredPos, k);

            Vector3 desiredLook = target.position + new Vector3(0f, lookUp, lookAhead - bias * (1f + lookBiasExtra));
            float maxB = CurrentMaxBias(Stateless.World.ChamberManager.Instance);
            _biasFrac = Mathf.Lerp(_biasFrac, maxB > 0f ? bias / maxB : 0f, k);
            _lookTarget = Vector3.Lerp(_lookTarget, desiredLook, k);
            if (gw > 0.0001f)
            {
                Vector3 oPos = new Vector3(_glideCx, glideRig.x + _glideDepth * glideRig.y, _glideMidZ + _glideDepth * glideRig.z);
                Vector3 oLook = new Vector3(_glideCx, 0.5f, _glideMidZ - _glideDepth * glideLookShift);
                transform.position = Vector3.Lerp(_followPos, oPos, gw);
                transform.LookAt(Vector3.Lerp(_lookTarget, oLook, gw));
            }
            else
            {
                transform.position = _followPos;
                transform.LookAt(_lookTarget);
            }
        }

        /// <summary>
        /// Metres to shift the rig north. Full while the player is in the south of the current
        /// chamber (where the 4 m dividers hide the puzzle), easing to zero by mid-chamber. A pure
        /// function of the player's z, so the existing damping keeps the move calm.
        /// </summary>
        private float ComputeNorthBias()
        {
            var mgr = Stateless.World.ChamberManager.Instance;
            float maxBias = CurrentMaxBias(mgr);
            if (maxBias <= 0f) return 0f;
            if (mgr == null || !mgr.TryGetCurrentFrame(out _, out float southZ, out float northZ)) return 0f;
            float depth = southZ - northZ;
            float ds = southZ - target.position.z;
            if (depth <= 0.1f || ds < -1f || ds > depth + 1f) return 0f;
            float t = Mathf.InverseLerp(biasFalloff.x * depth, biasFalloff.y * depth, ds);
            t = t * t * (3f - 2f * t);
            return maxBias * (1f - t);
        }

        private float CurrentMaxBias(Stateless.World.ChamberManager mgr)
        {
            if (mgr != null && chamberNorthBias != null)
            {
                int i = mgr.CurrentIndex;
                if (i >= 0 && i < chamberNorthBias.Length && chamberNorthBias[i] >= 0f) return chamberNorthBias[i];
            }
            return northBias;
        }

        private void UpdateIsometric(float k)
        {
            if (_cam != null)
            {
                _cam.orthographic = true;
                _cam.orthographicSize = isoOrthographicSize;
            }

            Quaternion rot = Quaternion.Euler(isoPitch, isoYaw, 0f);
            Vector3 desiredPos = target.position + rot * Vector3.back * isoDistance;
            transform.position = Vector3.Lerp(transform.position, desiredPos, k);
            _followPos = transform.position;
            transform.rotation = rot;
        }
    }
}
