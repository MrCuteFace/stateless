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
        [SerializeField] private float up = 8.3f;
        [SerializeField] private float back = 7.6f;
        [SerializeField] private float lookAhead = -0.6f;
        [SerializeField] private float lookUp = 0.9f;
        [SerializeField] private float fieldOfView = 48f;

        [Tooltip("Exponential damping rate. player.js uses k = 1 - exp(-4.5 * dt).")]
        [SerializeField] private float damping = 4.5f;

        [Header("Chamber framing (observe before acting)")]
        [Tooltip("While the player is in the south part of a chamber, shift the whole rig this far north (metres) so the far half of the room fits in frame. Eases out as the player moves into the north half. 0 disables.")]
        [SerializeField] private float northBias = 1.5f;
        [Tooltip("The look target shifts north by bias * (1 + this), i.e. the rig also pitches a little shallower to reach the far wall.")]
        [SerializeField] private float lookBiasExtra = 0.5f;
        [Tooltip("Extra vertical FOV (degrees) at full bias, so the far half fits without moving the player out of the middle of the frame.")]
        [SerializeField] private float fovBoost = 7f;
        [Tooltip("Fraction of chamber depth (from the south edge) where the bias starts to ease out, and where it reaches zero.")]
        [SerializeField] private Vector2 biasFalloff = new Vector2(0.35f, 0.65f);

        [Header("Isometric Preview (toggle to compare against the 3/4 follow view above)")]
        [Tooltip("ON = classic diagonal isometric (orthographic, 45deg yaw, 35.264deg pitch). OFF = original 3/4 follow view.")]
        [SerializeField] private bool isometricPreview = false;
        [SerializeField] private float isoPitch = 35.264f;
        [SerializeField] private float isoYaw = 45f;
        [SerializeField] private float isoDistance = 11f;
        [SerializeField] private float isoOrthographicSize = 6f;

        private Camera _cam;
        private Vector3 _lookTarget;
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
        }

        private void LateUpdate()
        {
            if (target == null) return;

            float k = 1f - Mathf.Exp(-damping * Time.deltaTime);

            if (_cam != null && !isometricPreview)
            {
                float offset = 0f;
                if (_kickDuration > 0f && _kickTime < _kickDuration)
                {
                    _kickTime += Time.deltaTime;
                    float u = Mathf.Clamp01(_kickTime / _kickDuration);
                    offset = _kickDegrees * (1f - u) * (1f - u);
                }
                _cam.fieldOfView = fieldOfView + offset + fovBoost * _biasFrac;
            }

            if (isometricPreview) UpdateIsometric(k);
            else UpdateFollow(k);
        }

        private void UpdateFollow(float k)
        {
            if (_cam != null && _cam.orthographic) _cam.orthographic = false;

            float bias = ComputeNorthBias();
            Vector3 desiredPos = target.position + new Vector3(0f, up, back - bias);
            transform.position = Vector3.Lerp(transform.position, desiredPos, k);

            Vector3 desiredLook = target.position + new Vector3(0f, lookUp, lookAhead - bias * (1f + lookBiasExtra));
            _biasFrac = Mathf.Lerp(_biasFrac, northBias > 0f ? bias / northBias : 0f, k);
            _lookTarget = Vector3.Lerp(_lookTarget, desiredLook, k);
            transform.LookAt(_lookTarget);
        }

        /// <summary>
        /// Metres to shift the rig north. Full while the player is in the south of the current
        /// chamber (where the 4 m dividers hide the puzzle), easing to zero by mid-chamber. A pure
        /// function of the player's z, so the existing damping keeps the move calm.
        /// </summary>
        private float ComputeNorthBias()
        {
            if (northBias <= 0f) return 0f;
            var mgr = Stateless.World.ChamberManager.Instance;
            if (mgr == null || !mgr.TryGetCurrentFrame(out _, out float southZ, out float northZ)) return 0f;
            float depth = southZ - northZ;
            float ds = southZ - target.position.z;
            if (depth <= 0.1f || ds < -1f || ds > depth + 1f) return 0f;
            float t = Mathf.InverseLerp(biasFalloff.x * depth, biasFalloff.y * depth, ds);
            t = t * t * (3f - 2f * t);
            return northBias * (1f - t);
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
            transform.rotation = rot;
        }
    }
}
