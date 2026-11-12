using UnityEngine;

namespace Stateless.World
{
    /// <summary>
    /// Combines any number of SignalSources into one condition and drives a SlidingDoor
    /// with the result. The Junction Room uses two of these with no code difference
    /// between them: the vent shutter reads the fuse socket alone, and the blast door
    /// requires the plate, the circuit and the lever together.
    ///
    /// That second gate is where the room's whole claim lives. Plate and circuit arm the
    /// door; the lever — reachable only as Gas, and only once the circuit has opened the
    /// vent — fires it. Three states, in one forced order, resolved by an AND.
    /// </summary>
    public class SignalGate : MonoBehaviour
    {
        public enum Mode { All, Any }

        [SerializeField] private SignalSource[] sources;
        [Tooltip("All = every source must be active. Any = one is enough.")]
        [SerializeField] private Mode mode = Mode.All;
        [SerializeField] private SlidingDoor door;
        [Tooltip("Extra things driven by the result. Each element must implement ISignalConsumer.")]
        [SerializeField] private MonoBehaviour[] consumers;
        [SerializeField] private bool logChanges = true;

        private bool _powered;

        public bool IsPowered => _powered;

        public event System.Action<bool> PoweredChanged;

        private void OnEnable()
        {
            if (sources == null) return;
            for (int i = 0; i < sources.Length; i++)
            {
                if (sources[i] != null) sources[i].Changed += HandleSourceChanged;
            }
            Evaluate(force: true);
        }

        private void OnDisable()
        {
            if (sources == null) return;
            for (int i = 0; i < sources.Length; i++)
            {
                if (sources[i] != null) sources[i].Changed -= HandleSourceChanged;
            }
        }

        private void HandleSourceChanged(SignalSource source, bool active) => Evaluate(force: false);

        private void Evaluate(bool force)
        {
            // An empty gate reads as unpowered. Under Mode.All the identity of AND is
            // true, so without this an unwired gate would silently hold its door open.
            bool result = false;
            if (sources != null && sources.Length > 0)
            {
                result = mode == Mode.All;
                for (int i = 0; i < sources.Length; i++)
                {
                    if (sources[i] == null) continue;
                    if (mode == Mode.All) result &= sources[i].IsActive;
                    else result |= sources[i].IsActive;
                }
            }

            if (!force && result == _powered) return;
            _powered = result;

            if (logChanges) Debug.Log($"[Gate] {name} -> {(result ? "POWERED" : "unpowered")}", this);
            if (door != null) door.SetOpen(result);
            DriveConsumers(result);
            PoweredChanged?.Invoke(result);
        }

        private void DriveConsumers(bool result)
        {
            if (consumers == null) return;
            for (int i = 0; i < consumers.Length; i++)
            {
                if (consumers[i] == null) continue;
                if (consumers[i] is ISignalConsumer c) c.SetPowered(result);
                else Debug.LogWarning($"[Gate] {name}: consumer '{consumers[i].name}' does not implement ISignalConsumer; ignored.", this);
            }
        }
    }
}
