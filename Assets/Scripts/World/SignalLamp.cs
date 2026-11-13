using UnityEngine;

namespace Stateless.World
{
    /// <summary>Emissive indicator that follows a SignalSource or is driven as an ISignalConsumer (PLAN 4.7).</summary>
    public class SignalLamp : MonoBehaviour, ISignalConsumer
    {
        [SerializeField] private SignalSource source;
        [SerializeField] private Renderer[] renderers;
        [SerializeField] private Color offEmission = Color.black;
        [SerializeField] private Color onEmission = new Color(0x4D / 255f, 1f, 0x9A / 255f) * 3f;
        [SerializeField] private Light accentLight;
        [SerializeField] private float rate = 10f;

        private static readonly int EmissionId = Shader.PropertyToID("_EmissionColor");
        private MaterialPropertyBlock _block;
        private bool _on;
        private float _t;
        private float _lightIntensity = -1f;

        public bool IsOn => _on;

        private void Awake()
        {
            _block = new MaterialPropertyBlock();
            if (accentLight != null) _lightIntensity = accentLight.intensity;
        }

        private void OnEnable()
        {
            if (source != null)
            {
                source.Changed += HandleChanged;
                _on = source.IsActive;
            }
            _t = _on ? 1f : 0f;
            Apply();
        }

        private void OnDisable()
        {
            if (source != null) source.Changed -= HandleChanged;
        }

        private void HandleChanged(SignalSource s, bool active) { _on = active; }

        public void SetPowered(bool powered) { _on = powered; }

        private void Update()
        {
            float target = _on ? 1f : 0f;
            if (Mathf.Approximately(_t, target)) return;
            _t = Mathf.MoveTowards(_t, target, rate * Time.deltaTime);
            Apply();
        }

        private void Apply()
        {
            if (_block == null) _block = new MaterialPropertyBlock();
            Color c = Color.Lerp(offEmission, onEmission, _t);
            if (renderers != null)
            {
                for (int i = 0; i < renderers.Length; i++)
                {
                    var r = renderers[i];
                    if (r == null) continue;
                    r.GetPropertyBlock(_block);
                    _block.SetColor(EmissionId, c);
                    r.SetPropertyBlock(_block);
                }
            }
            if (accentLight != null)
            {
                if (_lightIntensity < 0f) _lightIntensity = accentLight.intensity;
                accentLight.enabled = _t > 0.01f;
                accentLight.intensity = _lightIntensity * _t;
            }
        }
    }
}
