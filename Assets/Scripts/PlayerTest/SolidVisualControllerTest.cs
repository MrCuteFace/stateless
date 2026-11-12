using UnityEngine;

namespace Stateless.PlayerTest
{
    /// <summary>
    /// Isolated copy of Stateless.Player.SolidVisualController wired to PlayerMotorTest
    /// instead of the shared PlayerMotor. See PlayerMotorTest for why this copy exists.
    /// </summary>
    [RequireComponent(typeof(Animator))]
    public class SolidVisualControllerTest : MonoBehaviour
    {
        [SerializeField] private float turnRate = 10f;
        [SerializeField] private float turnSpeedThreshold = 0.2f;

        private static readonly int SpeedParam = Animator.StringToHash("Speed");
        private static readonly int JumpParam = Animator.StringToHash("Jump");
        private static readonly int PushingParam = Animator.StringToHash("Pushing");

        private Animator _animator;
        private Rigidbody _rb;
        private PlayerMotorTest _motor;

        private void Awake()
        {
            _animator = GetComponent<Animator>();
            _rb = GetComponentInParent<Rigidbody>();
            _motor = GetComponentInParent<PlayerMotorTest>();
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
