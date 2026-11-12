using UnityEngine;

namespace Stateless.Player
{
    /// <summary>
    /// Drives the Solid visual's Animator (Idle/Walk via a "Speed" float) and turns
    /// the model to face its horizontal movement direction. Purely cosmetic — the
    /// player capsule itself never rotates, so this has no effect on PlayerMotor's
    /// world-axis physics (see PlayerMotor's input-mapping comment).
    /// </summary>
    [RequireComponent(typeof(Animator))]
    public class SolidVisualController : MonoBehaviour
    {
        [Tooltip("Exponential yaw-turn rate toward the movement direction (k = 1 - exp(-turnRate * dt)).")]
        [SerializeField] private float turnRate = 10f;
        [Tooltip("Horizontal speed below which facing holds its last direction instead of chasing velocity noise near zero.")]
        [SerializeField] private float turnSpeedThreshold = 0.2f;

        private static readonly int SpeedParam = Animator.StringToHash("Speed");
        private static readonly int JumpParam = Animator.StringToHash("Jump");
        private static readonly int PushingParam = Animator.StringToHash("Pushing");

        private Animator _animator;
        private Rigidbody _rb;
        private PlayerMotor _motor;

        private void Awake()
        {
            _animator = GetComponent<Animator>();
            _rb = GetComponentInParent<Rigidbody>();
            _motor = GetComponentInParent<PlayerMotor>();
        }

        private void OnEnable()
        {
            _motor.Jumped += HandleJumped;
        }

        private void OnDisable()
        {
            _motor.Jumped -= HandleJumped;
        }

        private void HandleJumped()
        {
            _animator.SetTrigger(JumpParam);
        }

        private void Update()
        {
            Vector3 v = _rb.linearVelocity;
            float speed = new Vector2(v.x, v.z).magnitude;

            _animator.SetFloat(SpeedParam, speed);
            _animator.SetBool(PushingParam, _motor.IsPushing);

            if (speed > turnSpeedThreshold)
            {
                Quaternion target = Quaternion.LookRotation(new Vector3(v.x, 0f, v.z), Vector3.up);
                float k = 1f - Mathf.Exp(-turnRate * Time.deltaTime);
                transform.localRotation = Quaternion.Slerp(transform.localRotation, target, k);
            }
        }
    }
}
