using UnityEngine;
using Stateless.Player;

namespace Stateless.World
{
    /// <summary>
    /// The final release lever, sitting on the pedestal beyond the vent duct. Latching:
    /// it is pulled once and stays pulled, because the player floats off the pedestal
    /// immediately afterwards and the blast door must not close behind them.
    ///
    /// Deliberately accepts the player in any state. Reaching it *is* the gate — the duct
    /// is the only route up and only Gas can drift through it — so adding a state
    /// restriction here would gate the same thing twice and read as arbitrary.
    /// </summary>
    [RequireComponent(typeof(Collider))]
    public class ReleaseLever : SignalSource
    {
        [Header("Handle visual")]
        [SerializeField] private Transform handle;
        [Tooltip("Local rotation the handle swings to once pulled.")]
        [SerializeField] private Vector3 pulledEuler = new Vector3(55f, 0f, 0f);
        [SerializeField] private float swingRate = 9f;

        private Quaternion _restRotation;
        private Quaternion _pulledRotation;

        private void Awake()
        {
            if (handle == null) return;
            _restRotation = handle.localRotation;
            _pulledRotation = Quaternion.Euler(pulledEuler);
        }

        private void OnTriggerEnter(Collider other)
        {
            if (other.GetComponentInParent<PlayerStateMachine>() == null) return;
            SetActive(true);
        }

        private void Update()
        {
            if (handle == null) return;

            Quaternion goal = IsActive ? _pulledRotation : _restRotation;
            float k = 1f - Mathf.Exp(-swingRate * Time.deltaTime);
            handle.localRotation = Quaternion.Slerp(handle.localRotation, goal, k);
        }
    }
}
