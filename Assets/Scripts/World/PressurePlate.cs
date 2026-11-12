using System.Collections.Generic;
using UnityEngine;
using Stateless.Player;

namespace Stateless.World
{
    /// <summary>
    /// Weight-triggered plate (GDD Section 3, "Pressure Plates"): held down by Solid, or
    /// by anything Solid can push onto it. Liquid and Gas have no mass worth the name and
    /// are ignored — which is the whole reason the crate exists, since the room needs the
    /// plate held while the player is somewhere else in another state.
    ///
    /// Weight is a resting contact, not mere presence: an occupant only counts while its
    /// lowest point is within restTolerance of the plate. Without that check the trigger
    /// volume alone decides, so jumping over the plate presses it in mid-air and jumping
    /// straight up off it never releases it — the capsule never leaves the volume.
    ///
    /// Occupancy is re-evaluated every FixedUpdate rather than only on trigger enter/exit.
    /// Unity fires no trigger event when a collider already inside changes what it *is*,
    /// so a player standing on the plate and pressing 2 would otherwise keep it held down
    /// as a puddle. That single detail is what makes the puzzle's first step read
    /// correctly: you can hold this yourself, but only by staying Solid.
    /// </summary>
    [RequireComponent(typeof(Collider))]
    public class PressurePlate : SignalSource
    {
        [Header("Weight check")]
        [Tooltip("How far above the plate an occupant's lowest point may sit and still count as standing on it. Anything higher is passing over the plate, not resting on it.")]
        [SerializeField] private float restTolerance = 0.35f;

        [Header("Pad visual")]
        [Tooltip("Child transform that sinks while the plate is held. Optional.")]
        [SerializeField] private Transform pad;
        [SerializeField] private float padDepression = 0.09f;
        [Tooltip("Exponential travel rate for the pad (k = 1 - exp(-rate * dt)).")]
        [SerializeField] private float padRate = 12f;

        private readonly List<Collider> _occupants = new List<Collider>();
        private Vector3 _padBase;

        private void Awake()
        {
            if (pad != null) _padBase = pad.localPosition;
        }

        private void OnTriggerEnter(Collider other)
        {
            if (!_occupants.Contains(other)) _occupants.Add(other);
        }

        private void OnTriggerExit(Collider other)
        {
            _occupants.Remove(other);
        }

        private void FixedUpdate()
        {
            SetActive(HasWeight());
        }

        private void Update()
        {
            if (pad == null) return;

            Vector3 goal = _padBase + Vector3.down * (IsActive ? padDepression : 0f);
            float k = 1f - Mathf.Exp(-padRate * Time.deltaTime);
            pad.localPosition = Vector3.Lerp(pad.localPosition, goal, k);
        }

        /// <summary>
        /// True while anything heavy enough is sitting in the trigger. Walks the list
        /// backwards so destroyed or disabled colliders can be pruned in the same pass.
        /// </summary>
        private bool HasWeight()
        {
            bool weighted = false;

            for (int i = _occupants.Count - 1; i >= 0; i--)
            {
                Collider c = _occupants[i];
                if (c == null || !c.enabled || !c.gameObject.activeInHierarchy)
                {
                    _occupants.RemoveAt(i);
                    continue;
                }

                // Airborne over the plate is not standing on it. Compared against the
                // plate's own origin so the pad's thickness never has to be accounted for.
                if (c.bounds.min.y > transform.position.y + restTolerance) continue;

                // GetComponentInParent, not GetComponent: the crate's collider sits on
                // the prefab root but the player's capsule is a sibling of its visuals,
                // and either could be nested further as the room grows.
                if (c.GetComponentInParent<PushableCrate>() != null)
                {
                    weighted = true;
                    continue;
                }

                var state = c.GetComponentInParent<PlayerStateMachine>();
                if (state != null && state.CurrentState == MatterState.Solid) weighted = true;
            }

            return weighted;
        }

        private void OnDrawGizmosSelected()
        {
            var col = GetComponent<Collider>();
            if (col == null) return;

            Gizmos.color = Application.isPlaying && IsActive ? Color.green : Color.yellow;
            Gizmos.DrawWireCube(col.bounds.center, col.bounds.size);
        }
    }
}
