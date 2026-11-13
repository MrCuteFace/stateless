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
        private static readonly int PushEffortParam = Animator.StringToHash("PushEffort");
        private static readonly int LocoRateParam = Animator.StringToHash("LocoRate");

        [Header("Push (CHARACTER_PLAN 4.1)")]
        [Tooltip("Hand-bone local axis along the fingers / out of the palm (tuned per hand in C02; re-tune after the C10 re-rig).")]
        [SerializeField] private Vector3 handFingerL = Vector3.up, handPalmL = Vector3.back;
        [SerializeField] private Vector3 handFingerR = Vector3.up, handPalmR = Vector3.back;   // C10: Robot_Rigged hand bones: +Y along the fingers, -Z out of the palm (T-pose palms down)
        [Tooltip("Extra euler rotation (degrees) applied to each hand after the palm-flat solve; tuned in C10 for the re-rigged robot.")]
        [SerializeField] private Vector3 handRotOffsetL = Vector3.zero, handRotOffsetR = Vector3.zero;
        [Header("Arms (CHARACTER_PLAN 4.4)")]
        [Tooltip("Both upper arms rotate this many degrees away from the body (about the body's forward axis) after the Animator, so the human arm poses clear the egg torso. Fades out while the arms are solved for push / carry.")]
        [SerializeField] private float armSpreadDeg = 12f;
        [SerializeField] private float squareYawRate = 14f;
        [SerializeField] private float leanBrace = 6f;
        [SerializeField] private float leanEffort = 8f;
        [SerializeField] private float elbowSide = 0.35f;
        [SerializeField] private float elbowDown = 0.15f;
        [SerializeField] private float elbowBack = 0.0f;
        [SerializeField] private float pushWalkSpeed = 2.0f;
        [SerializeField] private float crateMovingThreshold = 0.15f;

        [Tooltip("Damping time (s) applied to the Speed parameter so blend-tree transitions never snap.")]
        [SerializeField] private float speedDamp = 0.08f;
        [Tooltip("Lateral offset of each hand from the carried object's position.")]
        [SerializeField] private float handSpread = 0.14f;
        [SerializeField] private float ikBlendRate = 10f;
        [Header("Pickup / carry (CHARACTER_PLAN 4.2, 4.3)")]
        [Tooltip("The full-body PickUp state only plays below this horizontal speed (m/s).")]
        [SerializeField] private float pickupMaxSpeed = 1.5f;
        [Tooltip("Right hand reaches the object from this time since pickup (weight 0 -> 1 over reachRamp), left hand from leftHandDelay.")]
        [SerializeField] private float rightHandStart = 0.10f, leftHandStart = 0.22f, reachRamp = 0.12f;
        [SerializeField] private float carryLayerRate = 10f;

        [Tooltip("The motor's ground probe reports grounded up to ~0.3 m above the floor and then creeps down. The visual is dropped to the real floor within this reach so landings never hover.")]
        [SerializeField] private float groundSnapReach = 0.45f;
        [SerializeField] private float groundSnapRate = 30f;
        [SerializeField] private LayerMask groundMask = ~(1 << 6);

        private readonly RaycastHit[] _ray = new RaycastHit[8];
        private float _baseY;
        private float _visualDrop;
        private bool _fullController; // false for legacy controllers (JunctionRoom) that lack the Wing A parameters
        private PlayerCarry _carry;
        private float _ikWeightR, _ikWeightL;
        private PushAssist _push;
        private bool _hasPushParams;
        private int _armsLayer = -1, _carryLayer = -1;
        private float _carryLayerWeight;
        private Transform _spine, _chest;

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
            foreach (var prm in _animator.parameters)
            {
                if (prm.nameHash == GroundedParam) _fullController = true;
                if (prm.nameHash == PushEffortParam) _hasPushParams = true;
            }
            _push = GetComponent<PushAssist>();
            if (_hasPushParams)
            {
                _armsLayer = _animator.GetLayerIndex("Arms");
                _carryLayer = _animator.GetLayerIndex("Carry");
                _spine = _animator.GetBoneTransform(HumanBodyBones.Spine);
                _chest = _animator.GetBoneTransform(HumanBodyBones.UpperChest);
                if (_chest == null) _chest = _animator.GetBoneTransform(HumanBodyBones.Chest);
                if (_chest == _spine) _chest = null;
            }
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
        private void HandlePickedUp(Carryable c)
        {
            if (!_fullController) return;
            // The full-body bend only plays when (nearly) standing; when moving the IK reach alone plays, so the feet never slide.
            Vector3 v = _rb.linearVelocity;
            if (new Vector2(v.x, v.z).magnitude < pickupMaxSpeed) _animator.SetTrigger(PickUpParam);
        }

        private void OnAnimatorIK(int layerIndex)
        {
            if (!_fullController || _hasPushParams) return;   // Wing A controller: carry hands are solved in LateUpdate (analytic, reaches the floor)
            bool carrying = _carry != null && _carry.IsHolding;
            float since = carrying ? _carry.TimeSincePickup : 0f;
            float wR = carrying ? Mathf.Clamp01((since - rightHandStart) / reachRamp) : 0f;
            float wL = carrying ? Mathf.Clamp01((since - leftHandStart) / reachRamp) : 0f;
            // Releasing: ease out instead of snapping.
            if (!carrying) { wR = _ikWeightR = Mathf.MoveTowards(_ikWeightR, 0f, ikBlendRate * Time.deltaTime); wL = _ikWeightL = Mathf.MoveTowards(_ikWeightL, 0f, ikBlendRate * Time.deltaTime); }
            else { _ikWeightR = wR; _ikWeightL = wL; }
            if (carrying)
            {
                Vector3 p = _carry.Held.transform.position;
                Vector3 side = transform.right * handSpread;
                _animator.SetIKPosition(AvatarIKGoal.LeftHand, p - side);
                _animator.SetIKPosition(AvatarIKGoal.RightHand, p + side);
            }
            _animator.SetIKPositionWeight(AvatarIKGoal.LeftHand, wL);
            _animator.SetIKPositionWeight(AvatarIKGoal.RightHand, wR);
        }

        // ---- push: spine lean + analytic two-arm IK, applied after the Animator has posed the skeleton ----
        // (Mecanim's hand IK would not bring the robot's short arms below ~1.4 m, so the arms are solved here directly.)
        private void LateUpdate()
        {
            if (_push == null || !_hasPushParams || _spine == null) return;
            ApplyArmSpread();
            bool carrying = _carry != null && _carry.IsHolding;
            if (carrying || _carryReach > 0.001f)
            {
                SolveCarryHands(carrying);
                return;
            }
            float lean = _push.Brace * leanBrace + _push.Effort * leanEffort;
            if (lean > 0.01f)
            {
                Vector3 axis = transform.right;
                float each = lean * (_chest != null ? 0.5f : 1f);
                _spine.rotation = Quaternion.AngleAxis(each, axis) * _spine.rotation;
                if (_chest != null) _chest.rotation = Quaternion.AngleAxis(each, axis) * _chest.rotation;
            }
            float w = _push.Reach;
            if (w < 0.001f) return;
            SolveArm(HumanBodyBones.LeftUpperArm, HumanBodyBones.LeftLowerArm, HumanBodyBones.LeftHand, _push.LeftHandTarget, -1f, w, handFingerL, handPalmL);
            SolveArm(HumanBodyBones.RightUpperArm, HumanBodyBones.RightLowerArm, HumanBodyBones.RightHand, _push.RightHandTarget, 1f, w, handFingerR, handPalmR);
        }

        private void ApplyArmSpread()
        {
            if (Mathf.Abs(armSpreadDeg) < 0.01f) return;
            float free = 1f - Mathf.Max(_push.Reach, _push.Brace, _carryReach, _carryLayerWeight);
            if (free < 0.001f) return;
            Transform ul = _animator.GetBoneTransform(HumanBodyBones.LeftUpperArm), ur = _animator.GetBoneTransform(HumanBodyBones.RightUpperArm);
            Vector3 f = transform.forward;
            // Positive rotation about forward moves a hanging arm toward +right (the character's right).
            if (ul != null) ul.rotation = Quaternion.AngleAxis(-armSpreadDeg * free, f) * ul.rotation;
            if (ur != null) ur.rotation = Quaternion.AngleAxis(armSpreadDeg * free, f) * ur.rotation;
        }

        // Carry: right hand reaches the object from rightHandStart, left from leftHandStart (CHARACTER_PLAN 4.2); both stay on it while carrying.
        private float _carryReachR, _carryReachL, _carryReach;
        private void SolveCarryHands(bool carrying)
        {
            float since = carrying ? _carry.TimeSincePickup : 0f;
            float tR = carrying ? Mathf.Clamp01((since - rightHandStart) / reachRamp) : 0f;
            float tL = carrying ? Mathf.Clamp01((since - leftHandStart) / reachRamp) : 0f;
            _carryReachR = carrying ? tR : Mathf.MoveTowards(_carryReachR, 0f, ikBlendRate * Time.deltaTime);
            _carryReachL = carrying ? tL : Mathf.MoveTowards(_carryReachL, 0f, ikBlendRate * Time.deltaTime);
            _carryReach = Mathf.Max(_carryReachR, _carryReachL);
            if (_carry == null || _carry.Held == null) return;
            Vector3 p = _carry.Held.transform.position;
            Vector3 r = transform.right, f = transform.forward;
            if (_carryReachL > 0.001f) SolveArm(HumanBodyBones.LeftUpperArm, HumanBodyBones.LeftLowerArm, HumanBodyBones.LeftHand, p - r * handSpread, -1f, _carryReachL, handFingerL, handPalmL, f, r, false);
            if (_carryReachR > 0.001f) SolveArm(HumanBodyBones.RightUpperArm, HumanBodyBones.RightLowerArm, HumanBodyBones.RightHand, p + r * handSpread, 1f, _carryReachR, handFingerR, handPalmR, f, r, false);
        }

        private void SolveArm(HumanBodyBones ub, HumanBodyBones lb, HumanBodyBones hb, Vector3 target, float side, float w, Vector3 fingerAxis, Vector3 palmAxis)
        {
            SolveArm(ub, lb, hb, target, side, w, fingerAxis, palmAxis, -_push.FaceNormal, _push.FaceRight, true);
        }

        // n = direction the body faces (into the face for a push), r = the body's right.
        private void SolveArm(HumanBodyBones ub, HumanBodyBones lb, HumanBodyBones hb, Vector3 target, float side, float w, Vector3 fingerAxis, Vector3 palmAxis, Vector3 facing, Vector3 rightDir, bool orientHand)
        {
            Transform u = _animator.GetBoneTransform(ub), l = _animator.GetBoneTransform(lb), h = _animator.GetBoneTransform(hb);
            if (u == null || l == null || h == null) return;
            Vector3 S = u.position, E = l.position, H = h.position;
            float l1 = Vector3.Distance(S, E), l2 = Vector3.Distance(E, H);
            Vector3 to = target - S;
            float d = Mathf.Clamp(to.magnitude, Mathf.Abs(l1 - l2) + 0.01f, (l1 + l2) * 0.999f);
            Vector3 dir = to.normalized;
            Vector3 T = S + dir * d;
            Vector3 n = -facing, r = rightDir;
            Vector3 hint = _spine.position + r * side * elbowSide - Vector3.up * elbowDown + n * elbowBack;
            Vector3 pv = Vector3.ProjectOnPlane(hint - S, dir);
            if (pv.sqrMagnitude < 1e-6f) pv = Vector3.down;
            pv.Normalize();
            float a = Mathf.Clamp((l1 * l1 + d * d - l2 * l2) / (2f * l1 * d), -1f, 1f);
            Vector3 E2 = S + dir * (l1 * a) + pv * (l1 * Mathf.Sqrt(1f - a * a));
            Quaternion q1 = Quaternion.FromToRotation(E - S, E2 - S);
            u.rotation = Quaternion.Slerp(Quaternion.identity, q1, w) * u.rotation;
            E = l.position; H = h.position;
            Quaternion q2 = Quaternion.FromToRotation(H - E, T - E);
            l.rotation = Quaternion.Slerp(Quaternion.identity, q2, w) * l.rotation;
            // Palm flat on the face, fingers up: hand axes (fingerAxis, palmAxis) -> world (up, -n).
            if (!orientHand) return;
            Quaternion world = Quaternion.LookRotation(Vector3.up, -n);
            Quaternion local = Quaternion.LookRotation(fingerAxis, palmAxis);
            Quaternion off = Quaternion.Euler(side < 0f ? handRotOffsetL : handRotOffsetR);
            h.rotation = Quaternion.Slerp(h.rotation, world * off * Quaternion.Inverse(local), w);
        }

        private void HandleJumped()
        {
            _animator.SetTrigger(JumpParam);
        }

        private void Update()
        {
            Vector3 v = _rb.linearVelocity;
            float speed = new Vector2(v.x, v.z).magnitude;

            float speedTarget = speed;
            float locoRate = 1f;
            if (_push != null && _hasPushParams)
            {
                _animator.SetFloat(PushEffortParam, _push.Effort);
                if (_armsLayer >= 0) _animator.SetLayerWeight(_armsLayer, _push.Brace);
                if (_push.Effort > 0.5f)
                {
                    float cv = _push.CrateSpeedAlongAxis;
                    // Slow pushes: pure Walk clip scaled by the crate's speed. Fast slides (above the scaled walk's 1.6x):
                    // drive the blend tree with the real crate speed so the stride stays the calibrated no-slide gait.
                    float walkMax = pushWalkSpeed * 1.6f;
                    if (cv <= crateMovingThreshold) { speedTarget = 0f; locoRate = 1f; }
                    else if (cv <= walkMax) { speedTarget = pushWalkSpeed; locoRate = Mathf.Max(0.35f, cv / pushWalkSpeed); }
                    else { speedTarget = cv; locoRate = 1f; }
                }
                _animator.SetFloat(LocoRateParam, locoRate);
                bool carryingNow = _carry != null && _carry.IsHolding;
                _carryLayerWeight = Mathf.MoveTowards(_carryLayerWeight, carryingNow ? 1f : 0f, Time.deltaTime * carryLayerRate);
                if (_carryLayer >= 0) _animator.SetLayerWeight(_carryLayer, _carryLayerWeight);
            }
            _animator.SetFloat(SpeedParam, speedTarget, speedDamp, Time.deltaTime);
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

            if (_push != null && _push.Brace > 0.5f && _push.HasTarget)
            {
                Quaternion face = Quaternion.LookRotation(-_push.FaceNormal, Vector3.up);
                float k = 1f - Mathf.Exp(-squareYawRate * Time.deltaTime);
                transform.localRotation = Quaternion.Slerp(transform.localRotation, face, k);
            }
            else if (speed > turnSpeedThreshold)
            {
                Quaternion target = Quaternion.LookRotation(new Vector3(v.x, 0f, v.z), Vector3.up);
                float k = 1f - Mathf.Exp(-turnRate * Time.deltaTime);
                transform.localRotation = Quaternion.Slerp(transform.localRotation, target, k);
            }
        }
    }
}
