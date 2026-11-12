using UnityEngine;

namespace Stateless.World
{
    /// <summary>
    /// Slides open along local +Y once powered by a DoorSocket, porting main.js's
    /// updateDoors (main.js:403-411): a moveToward ease toward open/closed over
    /// ~1.1s, with the collider disabled past 70% progress so the player can pass
    /// through before the slide animation finishes.
    /// </summary>
    public class SlidingDoor : MonoBehaviour, ISignalConsumer
    {
        [Tooltip("How far the door rises (local Y) when fully open.")]
        [SerializeField] private float slideDistance = 3f;
        [Tooltip("Seconds to fully open/close.")]
        [SerializeField] private float openDuration = 1.1f;
        [Tooltip("Progress (0-1) past which the collider disables, letting the player pass before the animation finishes.")]
        [SerializeField] private float colliderDisableProgress = 0.7f;

        private Collider _collider;
        private float _baseY;
        private float _progress;
        private bool _open;

        private void Awake()
        {
            _collider = GetComponent<Collider>();
            _baseY = transform.localPosition.y;
        }

        /// <summary>Called by DoorSocket once its Carryable is seated.</summary>
        public void Open() => SetOpen(true);

        /// <summary>
        /// Drive the door from a condition that can also stop being true — SignalGate uses
        /// this. Open() stays as-is so DoorSocket's one-way "seated, therefore powered"
        /// call keeps working untouched.
        /// </summary>
        public void SetOpen(bool open)
        {
            if (_open == open) return;
            _open = open;
            OpenChanged?.Invoke(open);
        }

        public void SetPowered(bool powered) => SetOpen(powered);

        public bool IsOpen => _open;
        public float Progress => _progress;
        public event System.Action<bool> OpenChanged;

        private void Update()
        {
            float target = _open ? 1f : 0f;
            float step = Time.deltaTime / openDuration;
            _progress = target > _progress
                ? Mathf.Min(target, _progress + step)
                : Mathf.Max(target, _progress - step);

            Vector3 pos = transform.localPosition;
            pos.y = _baseY + _progress * slideDistance;
            transform.localPosition = pos;

            if (_collider != null) _collider.enabled = _progress <= colliderDisableProgress;
        }
    }
}
