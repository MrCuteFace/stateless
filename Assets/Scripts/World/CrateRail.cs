using UnityEngine;

namespace Stateless.World
{
    /// <summary>Constrains a PushableCrate to slide along one cardinal axis within [minOffset, maxOffset] of its start (PLAN 4.6).</summary>
    [RequireComponent(typeof(Rigidbody))]
    public class CrateRail : MonoBehaviour
    {
        [SerializeField] private Vector3 worldAxis = Vector3.right;
        [SerializeField] private float minOffset = -2f;
        [SerializeField] private float maxOffset = 2f;

        private Rigidbody _rb;
        private Vector3 _start;
        private Vector3 _axis;

        private void Awake()
        {
            _rb = GetComponent<Rigidbody>();
            _start = _rb.position;
            _axis = worldAxis.sqrMagnitude > 0f ? worldAxis.normalized : Vector3.right;

            var c = RigidbodyConstraints.FreezeRotation;
            if (Mathf.Abs(_axis.x) > 0.5f) c |= RigidbodyConstraints.FreezePositionZ;
            else c |= RigidbodyConstraints.FreezePositionX;
            _rb.constraints = c;
        }

        private void FixedUpdate()
        {
            float offset = Vector3.Dot(_rb.position - _start, _axis);
            float clamped = Mathf.Clamp(offset, minOffset, maxOffset);
            if (Mathf.Approximately(offset, clamped)) return;

            _rb.position += _axis * (clamped - offset);
            Vector3 v = _rb.linearVelocity;
            _rb.linearVelocity = v - _axis * Vector3.Dot(v, _axis);
        }
    }
}
