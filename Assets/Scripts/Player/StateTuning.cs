using UnityEngine;

namespace Stateless.Player
{
    /// <summary>
    /// Per-state movement + physical profile, ported from the three.js prototype's
    /// TUNE/DIMS tables (prototype/js/player.js:6-18).
    ///
    /// Solid and Liquid share PlayerMotor's grounded/falling branch and use
    /// gravity/accel/airAccel/brake/jumpVelocity. Gas uses its own omni-directional
    /// branch instead: accel doubles as both horizontal drift and vertical rise-while-
    /// Space-held power, gravity is repurposed as a gentle sink pull applied only while
    /// Space is released (a deliberate deviation from the prototype's permanent
    /// buoyancy), and drag exponentially damps all three axes every tick.
    /// </summary>
    [System.Serializable]
    public class StateTuning
    {
        [Header("Movement")]
        public float gravity = -25f;
        public float accel = 42f;
        public float airAccel = 16f;
        public float maxSpeed = 6f;
        public float brake = 12f;
        [Tooltip("0 disables jumping entirely for this state (matches Liquid/Gas in the prototype).")]
        public float jumpVelocity = 8f;
        [Tooltip("Gas only: exponential drag applied to all 3 velocity axes each tick (player.js TUNE.G.drag).")]
        public float drag = 0f;

        [Header("Physical")]
        public float mass = 80f;
        public float colliderRadius = 0.35f;
        public float colliderHeight = 1.7f;

        /// <summary>
        /// Local CapsuleCollider center that keeps the capsule's bottom pinned to the
        /// GameObject's own origin (feet), so switching state never moves the feet or
        /// requires repositioning the transform.
        /// </summary>
        public Vector3 ColliderCenter => new Vector3(0f, colliderHeight * 0.5f, 0f);
    }
}
