using UnityEngine;
using Stateless.World;

namespace Stateless.FX
{
    /// <summary>
    /// The three lamp dots above a chamber's exit door (T30). While the door is shut each dot shows one input of the door's gate:
    /// dim in that source's colour when off, bright when on. Once the door opens all dots go green.
    /// With one input all three dots follow it; with two the last dot repeats the second.
    /// </summary>
    public class DoorHeadLamps : MonoBehaviour
    {
        [SerializeField] private SlidingDoor door;
        [SerializeField] private Renderer[] dots;
        [SerializeField] private SignalSource[] inputs;
        [SerializeField] private Color[] inputColors;
        [SerializeField] private Color openColor = new Color(0.1f, 1f, 0.4f);
        [SerializeField] private Color idleColor = new Color(1f, 0.35f, 0.2f);
        [SerializeField] private float onGain = 0.65f;
        [SerializeField] private float dimGain = 0.2f;
        [SerializeField] private float rate = 8f;

        private static readonly int EmissionId = Shader.PropertyToID("_EmissionColor");
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private Material[] _mats;
        private Color[] _cur;

        public SlidingDoor Door => door;

        private void Awake()
        {
            int n = dots != null ? dots.Length : 0;
            _mats = new Material[n];
            _cur = new Color[n];
            for (int i = 0; i < n; i++)
            {
                if (dots[i] == null) continue;
                _mats[i] = dots[i].material;
                _mats[i].EnableKeyword("_EMISSION");
                _mats[i].globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
                _cur[i] = Target(i);
            }
            Apply();
        }

        private void OnDestroy()
        {
            if (_mats != null) foreach (var m in _mats) if (m != null) Destroy(m);
        }

        private Color Target(int dot)
        {
            if (door != null && door.IsOpen) return openColor * onGain;
            int n = inputs != null ? inputs.Length : 0;
            if (n == 0) return idleColor * dimGain;
            int idx = Mathf.Min(dot, n - 1);
            Color c = inputColors != null && idx < inputColors.Length ? inputColors[idx] : idleColor;
            bool on = inputs[idx] != null && inputs[idx].IsActive;
            return c * (on ? onGain : dimGain);
        }

        private void Update()
        {
            for (int i = 0; i < _cur.Length; i++)
                _cur[i] = Color.Lerp(_cur[i], Target(i), 1f - Mathf.Exp(-rate * Time.deltaTime));
            Apply();
        }

        private void Apply()
        {
            for (int i = 0; i < _mats.Length; i++)
            {
                if (_mats[i] == null) continue;
                _mats[i].SetColor(EmissionId, _cur[i]);
                float peak = Mathf.Max(_cur[i].r, _cur[i].g, _cur[i].b);
                _mats[i].SetColor(BaseColorId, peak > 0.0001f ? _cur[i] / Mathf.Max(peak, 1f) * 0.8f : new Color(0.04f, 0.05f, 0.08f));
            }
        }
    }
}
