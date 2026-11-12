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
                _cam.fieldOfView = fieldOfView + offset;
            }

            if (isometricPreview) UpdateIsometric(k);
            else UpdateFollow(k);
        }

        private void UpdateFollow(float k)
        {
            if (_cam != null && _cam.orthographic) _cam.orthographic = false;

            Vector3 desiredPos = target.position + new Vector3(0f, up, back);
            transform.position = Vector3.Lerp(transform.position, desiredPos, k);

            Vector3 desiredLook = target.position + new Vector3(0f, lookUp, lookAhead);
            _lookTarget = Vector3.Lerp(_lookTarget, desiredLook, k);
            transform.LookAt(_lookTarget);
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
