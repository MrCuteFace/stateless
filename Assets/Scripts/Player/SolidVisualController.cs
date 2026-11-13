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

        [Header("Pose fixes (C12)")]
        [Tooltip("Squat-and-reach pickup (replaces the clip's deep bend): hips drop (m), back (m), pitch of hips/spine/chest (deg), head/neck counter-pitch (deg).")]
        [SerializeField] private float squatDrop = 0.28f, squatLunge = 0.20f, squatHipsPitch = 8f, squatSpinePitch = 12f, squatChestPitch = 10f, squatNeckPitch = -8f, squatHeadPitch = -12f;   // C19a P1: drop 0.36 -> 0.28, lunge 0.35 -> 0.20, pitches ~30 % less (it read as crawling on its knees)
        [Tooltip("Pickup squat timing (s since the press): down by squatDown, hold until squatHold, up by squatUp.")]
        [SerializeField] private float squatDown = 0.20f, squatHold = 0.34f, squatUp = 0.74f;
        [Tooltip("While pushing, leg swing is scaled to this fraction (short heavy shuffle); LocoRate is raised by 1/this so the planted foot does not skate.")]
        [SerializeField] private float pushStrideScale = 0.6f;
        [Tooltip("LocoRate = crate speed / (pushWalkSpeed x this) while pushing (tuned so the planted foot does not skate).")]
        private float pushCadenceDiv = 0.6f;   // not serialized: tuned in code
        [Tooltip("Run: torso lean (Hips->Neck vs vertical, deg) above this is counter-rotated out of Spine and Chest, scaled in between runSpeedFrom..runSpeedTo.")]
        [SerializeField] private float runLeanMax = 10f, runSpeedFrom = 3f, runSpeedTo = 6f;
        [Header("Idle fidget (C12)")]
        [SerializeField] private float fidgetDelay = 4f, fidgetRepeatMin = 5f, fidgetRepeatMax = 9f;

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
        private Transform _spine, _chest, _hips, _neck, _head;
        private Transform[] _legBones;           // L upper, L lower, R upper, R lower
        private Quaternion[] _legBind;
        private Transform _footL, _footR;
        private float _pickupStart = -10f;
        private Vector3 _pickupObj;
        private float _idleTimer, _nextFidget;
        private PlayerStateMachine _machine;
        private static readonly int FidgetState = Animator.StringToHash("Idle_Fidget");
        private static readonly int RefuseState = Animator.StringToHash("Refuse");
        private float _squatW;
        private Vector3 _stepApplied;   // C19a P1: current visual step offset toward a far pickup (world, undone every frame)
        /// <summary>Diagnostics (C12): last measured torso lean (deg) before / after the run counter-rotation and the current squat weight.</summary>
        public float DiagLean, DiagLeanAfter, DiagSquat;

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
                _hips = _animator.GetBoneTransform(HumanBodyBones.Hips);
                _neck = _animator.GetBoneTransform(HumanBodyBones.Neck);
                _head = _animator.GetBoneTransform(HumanBodyBones.Head);
                _footL = _animator.GetBoneTransform(HumanBodyBones.LeftFoot);
                _footR = _animator.GetBoneTransform(HumanBodyBones.RightFoot);
                _legBones = new[] { _animator.GetBoneTransform(HumanBodyBones.LeftUpperLeg), _animator.GetBoneTransform(HumanBodyBones.LeftLowerLeg),
                                    _animator.GetBoneTransform(HumanBodyBones.RightUpperLeg), _animator.GetBoneTransform(HumanBodyBones.RightLowerLeg) };
                _legBind = new Quaternion[4];
                for (int i = 0; i < 4; i++) _legBind[i] = _legBones[i] != null ? _legBones[i].localRotation : Quaternion.identity;
            }
            _machine = GetComponentInParent<PlayerStateMachine>();
            _nextFidget = fidgetDelay;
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
            if (_machine != null) _machine.SwitchRefused += HandleRefused;
            _idleTimer = 0f; _nextFidget = fidgetDelay;
        }

        private void OnDisable()
        {
            _motor.Jumped -= HandleJumped;
            _motor.Landed -= HandleLanded;
            if (_carry != null) _carry.PickedUp -= HandlePickedUp;
            if (_machine != null) _machine.SwitchRefused -= HandleRefused;
        }

        // C12: head shake on a refused switch (Solid only; the Refuse state returns to Locomotion by itself).
        private void HandleRefused(MatterState target)
        {
            if (!_fullController || !_hasPushParams || !isActiveAndEnabled) return;
            if (_machine != null && _machine.CurrentState != MatterState.Solid) return;
            if (_animator.HasState(0, RefuseState)) _animator.CrossFadeInFixedTime(RefuseState, 0.05f, 0, 0f);
            _idleTimer = 0f;
        }

        private void HandleLanded(float downSpeed) { if (_fullController) _animator.SetTrigger(LandParam); }
        private void HandlePickedUp(Carryable c)
        {
            if (!_fullController) return;
            // The full-body bend only plays when (nearly) standing; when moving the IK reach alone plays, so the feet never slide.
            Vector3 v = _rb.linearVelocity;
            if (new Vector2(v.x, v.z).magnitude < pickupMaxSpeed) { _animator.SetTrigger(PickUpParam); _pickupStart = Time.time; _pickupObj = c.transform.position; }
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
            ApplyMorphArmSettle();
            ApplyPushStride();
            ApplySquat();
            ApplyRunLean();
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

        // ---- C19a A1: the Condense / Rise clips end with the arms ~45 deg out (the clip only settles after the 300 ms morph window).
        // While one of those states plays, both arms are rotated toward the idle hang (down, armSpreadDeg out) by a weight that is 1 at
        // clip time ~0.65 (the end of the morph), then fades with the exit transition so the Locomotion idle takes over without a pop.
        private void ApplyMorphArmSettle()
        {
            var st = _animator.GetCurrentAnimatorStateInfo(0);
            if (!st.IsName("Morph_Condense") && !st.IsName("Morph_Rise")) return;
            if (_push.Reach > 0.01f || _carryReach > 0.01f) return;
            float w = Smooth(Mathf.InverseLerp(0.10f, 0.65f, st.normalizedTime));
            if (_animator.IsInTransition(0)) w *= 1f - _animator.GetAnimatorTransitionInfo(0).normalizedTime;
            if (w < 0.001f) return;
            Vector3 r = transform.right, f = transform.forward;
            float sp = armSpreadDeg * Mathf.Deg2Rad;
            for (int i = 0; i < 2; i++)
            {
                float side = i == 0 ? -1f : 1f;   // left arm hangs toward -right
                Transform u = _animator.GetBoneTransform(i == 0 ? HumanBodyBones.LeftUpperArm : HumanBodyBones.RightUpperArm);
                Transform l = _animator.GetBoneTransform(i == 0 ? HumanBodyBones.LeftLowerArm : HumanBodyBones.RightLowerArm);
                Transform h = _animator.GetBoneTransform(i == 0 ? HumanBodyBones.LeftHand : HumanBodyBones.RightHand);
                if (u == null || l == null || h == null) continue;
                Vector3 hang = (-Vector3.up * Mathf.Cos(sp) + r * side * Mathf.Sin(sp) + f * 0.05f).normalized;
                u.rotation = Quaternion.Slerp(Quaternion.identity, Quaternion.FromToRotation(l.position - u.position, hang), w) * u.rotation;
                l.rotation = Quaternion.Slerp(Quaternion.identity, Quaternion.FromToRotation(h.position - l.position, hang), w) * l.rotation;
            }
        }

        // ---- C12 pose fixes ----
        private static float Smooth(float u) { u = Mathf.Clamp01(u); return u * u * (3f - 2f * u); }

        /// <summary>Squat weight 0..1 for t seconds since the pickup press (down, hold at the bottom, up).</summary>
        public float SquatWeightAt(float t)
        {
            if (t < 0f || t > squatUp) return 0f;
            if (t < squatDown) return Smooth(t / squatDown);
            if (t < squatHold) return 1f;
            return 1f - Smooth((t - squatHold) / Mathf.Max(0.01f, squatUp - squatHold));
        }

        // Squat-and-reach: hips drop, knees bend (two-bone leg solve keeps the feet where the clip put them), back stays under ~40 deg, head up.
        private void ApplySquat()
        {
            _squatW = SquatWeightAt(Time.time - _pickupStart);
            DiagSquat = _squatW;
            transform.position -= _stepApplied; _stepApplied = Vector3.zero;   // undo last frame's visual step
            if (_squatW < 0.001f || _hips == null || _legBones[0] == null || _legBones[2] == null) return;
            float w = _squatW;
            Vector3 right = transform.right, fwd = transform.forward;
            // C19a P1: far object -> a short VISUAL step toward it first (<= 0.5 m, in over the first part of the squat, back with the rise);
            // the physics body does not move. The leg solve below then keeps whatever foot positions this gives.
            Vector3 toObjStep = _pickupObj - transform.position; toObjStep.y = 0f;
            float stepDist = Mathf.Clamp(toObjStep.magnitude - 0.8f, 0f, 0.5f);
            if (stepDist > 0.001f && toObjStep.sqrMagnitude > 1e-4f)
            {
                _stepApplied = toObjStep.normalized * (stepDist * Smooth(w * 1.4f));
                transform.position += _stepApplied;
            }
            Vector3 fl = _footL.position, fr = _footR.position;
            Quaternion rl = _footL.rotation, rr = _footR.rotation;
            // Objects up to 1.8 m away: the hips lunge toward the object (feet stay planted, the leg solve absorbs it) so the hands can reach the floor.
            Vector3 toObj = _pickupObj - transform.position; toObj.y = 0f;
            toObj = _pickupObj - transform.position; toObj.y = 0f;   // after the step
            float lunge = Mathf.Clamp(toObj.magnitude - 0.55f, 0f, squatLunge);
            Vector3 lungeDir = toObj.sqrMagnitude > 1e-4f ? toObj.normalized : fwd;
            _hips.position += Vector3.down * (squatDrop * w) + lungeDir * (lunge * w);
            _hips.rotation = Quaternion.AngleAxis(squatHipsPitch * w, right) * _hips.rotation;
            _spine.rotation = Quaternion.AngleAxis(squatSpinePitch * w, right) * _spine.rotation;
            if (_chest != null) _chest.rotation = Quaternion.AngleAxis(squatChestPitch * w, right) * _chest.rotation;
            if (_neck != null) _neck.rotation = Quaternion.AngleAxis(squatNeckPitch * w, right) * _neck.rotation;
            if (_head != null) _head.rotation = Quaternion.AngleAxis(squatHeadPitch * w, right) * _head.rotation;
            SolveTwoBone(_legBones[0], _legBones[1], _footL, fl, fl + Vector3.up * 0.5f + fwd * 0.7f);
            SolveTwoBone(_legBones[2], _legBones[3], _footR, fr, fr + Vector3.up * 0.5f + fwd * 0.7f);
            _footL.rotation = rl; _footR.rotation = rr;
        }

        private static void SolveTwoBone(Transform u, Transform l, Transform h, Vector3 target, Vector3 hint)
        {
            Vector3 S = u.position, E = l.position, H = h.position;
            float l1 = Vector3.Distance(S, E), l2 = Vector3.Distance(E, H);
            Vector3 to = target - S;
            float d = Mathf.Clamp(to.magnitude, Mathf.Abs(l1 - l2) + 0.01f, (l1 + l2) * 0.999f);
            Vector3 dir = to.normalized;
            Vector3 pv = Vector3.ProjectOnPlane(hint - S, dir);
            if (pv.sqrMagnitude < 1e-6f) pv = Vector3.forward;
            pv.Normalize();
            float a = Mathf.Clamp((l1 * l1 + d * d - l2 * l2) / (2f * l1 * d), -1f, 1f);
            Vector3 E2 = S + dir * (l1 * a) + pv * (l1 * Mathf.Sqrt(1f - a * a));
            u.rotation = Quaternion.FromToRotation(E - S, E2 - S) * u.rotation;
            E = l.position; H = h.position;
            l.rotation = Quaternion.FromToRotation(H - E, (S + dir * d) - E) * l.rotation;
        }

        // Pushing: the Walk clip's leg swing is scaled down (short heavy shuffle); Update raises LocoRate by 1/scale so the stride stays no-slide.
        private void ApplyPushStride()
        {
            if (_legBones == null || _push.Effort < 0.01f || _legBones[0] == null) return;
            float k = Mathf.Lerp(1f, pushStrideScale, Smooth(_push.Effort));
            Quaternion rl = _footL.rotation, rr = _footR.rotation;
            // only the thighs (stride length); the knees keep their flexion so the swing foot still lifts
            for (int i = 0; i < 4; i += 2) _legBones[i].localRotation = Quaternion.Slerp(_legBind[i], _legBones[i].localRotation, k);
            _footL.rotation = rl; _footR.rotation = rr;
        }

        // Run: the sprint clip leans 35-40 deg; counter-rotate Spine/Chest so the torso (Hips->Neck) stays near runLeanMax, scaled by speed.
        private void ApplyRunLean()
        {
            if (_hips == null || _neck == null) return;
            Vector3 v = _neck.position - _hips.position;
            float lean = Mathf.Atan2(Vector3.Dot(v, transform.forward), Vector3.Dot(v, Vector3.up)) * Mathf.Rad2Deg;
            DiagLean = lean; DiagLeanAfter = lean;
            float sp = _animator.GetFloat(SpeedParam);
            float w = Smooth((sp - runSpeedFrom) / (runSpeedTo - runSpeedFrom)) * (_motor.IsGrounded ? 1f : 0f) * (1f - Mathf.Clamp01(_push.Brace + _squatW));
            if (w < 0.001f) return;
            Vector3 axis = transform.right;
            // Spine/Chest sit part-way up the Hips->Neck line, so a counter-rotation of e removes only ~0.6 e of the measured lean: iterate twice.
            for (int pass = 0; pass < 2; pass++)
            {
                float excess = Mathf.Max(0f, lean - runLeanMax) * w;
                if (excess < 0.01f) break;
                float each = -excess * (_chest != null ? 0.5f : 1f) * (pass == 0 ? 1.2f : 0.8f);
                _spine.rotation = Quaternion.AngleAxis(each, axis) * _spine.rotation;
                if (_chest != null) _chest.rotation = Quaternion.AngleAxis(each, axis) * _chest.rotation;
                Vector3 v2 = _neck.position - _hips.position;
                lean = Mathf.Atan2(Vector3.Dot(v2, transform.forward), Vector3.Dot(v2, Vector3.up)) * Mathf.Rad2Deg;
            }
            DiagLeanAfter = lean;
        }

        private void UpdateFidget(float speed)
        {
            bool idle = speed < 0.1f && _motor.IsGrounded && !(_carry != null && _carry.IsHolding) && _push.Brace < 0.05f
                        && _animator.GetCurrentAnimatorStateInfo(0).IsName("Locomotion") && !_animator.IsInTransition(0)
                        && (_machine == null || _machine.CurrentState == MatterState.Solid) && Time.time - _pickupStart > 1f;
            if (!idle) { _idleTimer = 0f; return; }
            _idleTimer += Time.deltaTime;
            if (_idleTimer >= _nextFidget && _animator.HasState(0, FidgetState))
            {
                _animator.CrossFadeInFixedTime(FidgetState, 0.15f, 0, 0f);
                _idleTimer = 0f;
                _nextFidget = Random.Range(fidgetRepeatMin, fidgetRepeatMax);
            }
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
                    else if (cv <= walkMax) { speedTarget = pushWalkSpeed; locoRate = Mathf.Max(0.35f, cv / (pushWalkSpeed * pushCadenceDiv)); }
                    else { speedTarget = cv; locoRate = 1f; }
                }
                _animator.SetFloat(LocoRateParam, locoRate);
                bool carryingNow = _carry != null && _carry.IsHolding;
                _carryLayerWeight = Mathf.MoveTowards(_carryLayerWeight, carryingNow ? 1f : 0f, Time.deltaTime * carryLayerRate);
                if (_carryLayer >= 0) _animator.SetLayerWeight(_carryLayer, _carryLayerWeight);
            }
            _animator.SetFloat(SpeedParam, speedTarget, speedDamp, Time.deltaTime);
            if (_fullController && _hasPushParams && _push != null) UpdateFidget(speed);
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
