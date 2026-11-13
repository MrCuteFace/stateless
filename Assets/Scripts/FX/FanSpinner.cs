using UnityEngine;
using Stateless.World;

namespace Stateless.FX
{
    /// <summary>Spins the fan Blades about their local Y axis, easing toward maxSpeed while the DraftZone runs (PLAN T20 / 6.3).</summary>
    public class FanSpinner : MonoBehaviour
    {
        [SerializeField] private Transform blades;
        [SerializeField] private DraftZone zone;
        [SerializeField] private float maxDegPerSecond = 900f;
        [SerializeField] private float spinUpTime = 0.6f;
        [SerializeField] private float spinDownTime = 1.2f;

        private float _speed;
        public float CurrentSpeed => _speed;

        private void Update()
        {
            bool running = zone != null && zone.IsRunning;
            float target = running ? maxDegPerSecond : 0f;
            float rate = maxDegPerSecond / (running ? spinUpTime : spinDownTime);
            _speed = Mathf.MoveTowards(_speed, target, rate * Time.deltaTime);
            if (blades != null && _speed > 0.01f)
                blades.Rotate(0f, _speed * Time.deltaTime, 0f, Space.Self);
        }
    }
}
