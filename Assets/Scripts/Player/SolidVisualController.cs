using UnityEngine;
using Stateless.World;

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
        private static readonly int GroundedParam = Animator.StringToHash("Grounded");
        private static readonly int VerticalSpeedParam = Animator.StringToHash("VerticalSpeed");
        private static readonly int CarryingParam = Animator.StringToHash("Carrying");
        private static readonly int PickUpParam = Animator.StringToHash("PickUp");
        private static readonly int LandParam = Animator.StringToHash("Land");

        [Tooltip("Damping time (s) applied to the Speed parameter so blend-tree transitions never snap.")]
        [SerializeField] private float speedDamp = 0.08f;
        [Tooltip("Lateral offset of each hand from the carried object's position.")]
        [SerializeField] private float handSpread = 0.14f;
        [SerializeField] private float ikBlendRate = 10f;

        [Tooltip("The motor's ground probe reports grounded up to ~0.3 m above the floor and then creeps down. The visual is dropped to the real floor within this reach so landings never hover.")]
        [SerializeField] private float groundSnapReach = 0.45f;
        [SerializeField] private float groundSnapRate = 30f;
        [SerializeField] private LayerMask groundMask = ~(1 << 6);

        private readonly RaycastHit[] _ray = new RaycastHit[8];
        private float _baseY;
        private float _visualDrop;
        private bool _fullController; // false for legacy controllers (JunctionRoom) that lack the Wing A parameters
        private PlayerCarry _carry;
        private float _ikWeight;

        private Animator _animator;
        private Rigidbody _rb;
        private PlayerMotor _motor;

        private void Awake()
        {
            _animator = GetComponent<Animator>();
            _rb = GetComponentInParent<Rigidbody>();
            _motor = GetComponentInParent<PlayerMotor>();
            _carry = GetComponentInParent<PlayerCarry>();
            _baseY = transform.localPosition.y;
            foreach (var prm in _animator.parameters) if (prm.nameHash == GroundedParam) _fullController = true;
        }

        // Distance from the player's feet (parent origin) down to real ground, or -1 if none within reach.
        private float GroundDistance()
        {
            Transform body = _motor.transform;
            Vector3 o = body.position + Vector3.up * 0.2f;
            int n = Physics.RaycastNonAlloc(o, Vector3.down, _ray, groundSnapReach + 0.2f, groundMask, QueryTriggerInteraction.Ignore);
            float best = float.MaxValue;
            for (int i = 0; i < n; i++)
            {
                if (_ray[i].transform.root == body.root) continue;
                if (_ray[i].distance < best) best = _ray[i].distance;
            }
            return best == float.MaxValue ? -1f : best - 0.2f;
        }

        private void OnEnable()
        {
            _motor.Jumped += HandleJumped;
            _motor.Landed += HandleLanded;
            if (_carry != null) _carry.PickedUp += HandlePickedUp;
        }

        private void OnDisable()
        {
            _motor.Jumped -= HandleJumped;
            _motor.Landed -= HandleLanded;
            if (_carry != null) _carry.PickedUp -= HandlePickedUp;
        }

        private void HandleLanded(float downSpeed) { if (_fullController) _animator.SetTrigger(LandParam); }
        private void HandlePickedUp(Carryable c) { if (_fullController) _animator.SetTrigger(PickUpParam); }

        private void OnAnimatorIK(int layerIndex)
        {
            if (!_fullController) return;
            bool carrying = _carry != null && _carry.IsHolding;
            _ikWeight = Mathf.MoveTowards(_ikWeight, carrying ? 1f : 0f, ikBlendRate * Time.deltaTime);
            if (carrying)
            {
                Vector3 p = _carry.Held.transform.position;
                Vector3 side = transform.right * handSpread;
                _animator.SetIKPosition(AvatarIKGoal.LeftHand, p - side);
                _animator.SetIKPosition(AvatarIKGoal.RightHand, p + side);
            }
            _animator.SetIKPositionWeight(AvatarIKGoal.LeftHand, _ikWeight);
            _animator.SetIKPositionWeight(AvatarIKGoal.RightHand, _ikWeight);
        }

        private void HandleJumped()
        {
            _animator.SetTrigger(JumpParam);
        }

        private void Update()
        {
            Vector3 v = _rb.linearVelocity;
            float speed = new Vector2(v.x, v.z).magnitude;

            _animator.SetFloat(SpeedParam, speed, speedDamp, Time.deltaTime);
            if (_fullController)
            {
                _animator.SetBool(GroundedParam, _motor.IsGrounded);
                _animator.SetFloat(VerticalSpeedParam, v.y);
                _animator.SetBool(CarryingParam, _carry != null && _carry.IsHolding);
            }
            _animator.SetBool(PushingParam, _motor.IsPushing);

            float drop = 0f;
            if (_motor.IsGrounded && v.y <= 0.1f)
            {
                float d = GroundDistance();
                if (d > 0f) drop = Mathf.Min(d, groundSnapReach);
            }
            _visualDrop = Mathf.Lerp(_visualDrop, drop, 1f - Mathf.Exp(-groundSnapRate * Time.deltaTime));
            var lp = transform.localPosition; lp.y = _baseY - _visualDrop; transform.localPosition = lp;

            if (speed > turnSpeedThreshold)
            {
                Quaternion target = Quaternion.LookRotation(new Vector3(v.x, 0f, v.z), Vector3.up);
                float k = 1f - Mathf.Exp(-turnRate * Time.deltaTime);
                transform.localRotation = Quaternion.Slerp(transform.localRotation, target, k);
            }
        }
    }
}
