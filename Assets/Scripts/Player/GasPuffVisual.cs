using UnityEngine;

namespace Stateless.Player
{
    /// <summary>
    /// Bobs each child sphere of the Gas visual out of phase, echoing the prototype's
    /// puff cluster (prototype/js/player.js buildVisuals + updateVisuals — six puffs
    /// each driven by their own sine phase).
    /// </summary>
    public class GasPuffVisual : MonoBehaviour
    {
        [SerializeField] private float bobAmplitude = 0.05f;
        [SerializeField] private float bobSpeed = 2f;

        private Transform[] _puffs;
        private Vector3[] _basePositions;
        private float[] _phases;

        private void Awake()
        {
            int count = transform.childCount;
            _puffs = new Transform[count];
            _basePositions = new Vector3[count];
            _phases = new float[count];
            for (int i = 0; i < count; i++)
            {
                _puffs[i] = transform.GetChild(i);
                _basePositions[i] = _puffs[i].localPosition;
                _phases[i] = i * (Mathf.PI * 2f / Mathf.Max(1, count));
            }
        }

        private void Update()
        {
            float t = Time.time;
            for (int i = 0; i < _puffs.Length; i++)
            {
                Vector3 offset = new Vector3(
                    Mathf.Sin(t * bobSpeed + _phases[i]) * bobAmplitude,
                    Mathf.Cos(t * bobSpeed * 0.8f + _phases[i]) * bobAmplitude,
                    Mathf.Sin(t * bobSpeed * 0.5f + _phases[i]) * bobAmplitude * 0.6f);
                _puffs[i].localPosition = _basePositions[i] + offset;
            }
        }
    }
}
