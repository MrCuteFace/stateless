using UnityEngine;
using Stateless.Player;

namespace Stateless.World
{
    /// <summary>
    /// Fakes an "authentic" push feel instead of relying on raw contact-derived
    /// momentum transfer. Real physics gave three problems: an off-center (corner)
    /// hit shoves the crate diagonally because it can't rotate away, high friction
    /// was locking the crate's velocity exactly to the player's, and the diagonal
    /// drift persisted even after that fix since raw contact forces were still
    /// acting alongside the scripted push.
    ///
    /// Instead, on contact we detect which face was hit, snap that to the nearest
    /// cardinal axis, cancel any velocity on the other horizontal axis (so raw
    /// contact response can't leak sideways motion in), and drive the crate's speed
    /// purely along the pushed axis. The crate always slides in a straight line
    /// relative to its own side, regardless of the angle the player approached
    /// from. Only Solid can push — checked here directly rather than relying on
    /// the mass difference to gate it.
    /// </summary>
    [RequireComponent(typeof(Rigidbody))]
    public class PushableCrate : MonoBehaviour
    {
        [Tooltip("Minimum speed the player must be closing on the face with before a push is applied — avoids phantom pushes from just brushing past.")]
        [SerializeField] private float minApproachSpeed = 0.5f;

        [Tooltip("Heavy-push feel: commanded push speed (m/s). Floor friction costs ~0.2 m/s, so 2.2 gives a real walking pace of ~2.0.")]
        [SerializeField] private float maxPushSpeed = 2.2f;
        [Tooltip("Heavy-push feel: the pushing player's acceleration while in contact (m/s^2).")]
        [SerializeField] private float pushAccel = 6.0f;

        private const float OverCapDecel = 40f;
        private Rigidbody _rb;

        private void Awake()
        {
            _rb = GetComponent<Rigidbody>();
        }

        private void OnCollisionStay(Collision collision)
        {
            Rigidbody otherRb = collision.rigidbody;
            if (otherRb == null) return;

            var stateMachine = otherRb.GetComponent<PlayerStateMachine>();
            if (stateMachine == null || stateMachine.CurrentState != MatterState.Solid) return;

            var carry = otherRb.GetComponent<PlayerCarry>();
            if (carry != null && carry.IsHolding) return;

            Vector3 pushDir = SnapToCardinal(collision.GetContact(0).normal);
            if (pushDir == Vector3.zero) return;

            var motor = otherRb.GetComponent<PlayerMotor>();
            float approachSpeed = Vector3.Dot(otherRb.linearVelocity, pushDir);
            if (approachSpeed < minApproachSpeed)
            {
                // A loaded push crawls: contact resolution can hold the player's own speed under the threshold. An already-running
                // push therefore continues as long as the player keeps steering into the face.
                Vector2 mi = motor.MoveInput;
                bool steering = motor.IsPushing && mi.sqrMagnitude > 0.01f && Vector3.Dot(new Vector3(mi.x, 0f, mi.y).normalized, pushDir) > 0.7f;
                if (!steering) return;
            }

            motor.NotifyPushing(maxPushSpeed, pushAccel);

            // Subjugate motion to the hit side: kill any drift on the other
            // horizontal axis so raw contact forces can't sneak diagonal motion
            // in behind the scripted push.
            Vector3 v = _rb.linearVelocity;
            if (Mathf.Abs(pushDir.x) > 0.5f) v.z = 0f;
            else v.x = 0f;
            _rb.linearVelocity = v;

            // Heavy push: the crate is driven to the player's commanded push speed (a walking pace ramped at pushAccel), so crate and
            // player move as one body. (A raw force alone was swallowed by the crate's damping + floor friction: the player crawled at
            // ~0.4 m/s.) Until the motor has a command (first contact frame) the crate just follows the cap ramp.
            float cmd = motor.PushCommandSpeed;
            if (cmd < 0f) cmd = Mathf.Min(maxPushSpeed, Mathf.Max(0f, Vector3.Dot(_rb.linearVelocity, pushDir)) + pushAccel * Time.fixedDeltaTime);
            float along = Vector3.Dot(_rb.linearVelocity, pushDir);
            _rb.linearVelocity += pushDir * (Mathf.MoveTowards(along, cmd, OverCapDecel * Time.fixedDeltaTime) - along);
        }

        /// <summary>Collapses a contact normal to whichever horizontal world axis it's closest to.</summary>
        private static Vector3 SnapToCardinal(Vector3 dir)
        {
            dir.y = 0f;
            if (dir.sqrMagnitude < 0.0001f) return Vector3.zero;
            return Mathf.Abs(dir.x) >= Mathf.Abs(dir.z)
                ? new Vector3(Mathf.Sign(dir.x), 0f, 0f)
                : new Vector3(0f, 0f, Mathf.Sign(dir.z));
        }
    }
}
