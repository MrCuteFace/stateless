using UnityEngine;

namespace Stateless.FX
{
    /// <summary>
    /// First version of the Gas cloud driver (CHARACTER_PLAN 5.5), living next to GasPuffVisual on Visual_Gas.
    /// Root scale = radius x density (so a cloud with density 0 is invisible), root local y = lift, the Mist emission rate follows density.
    /// C13 rebuilds the cloud with a Cloud pivot, a core and a light; the contract (<see cref="Apply"/>) stays.
    /// </summary>
    public class GasCloudVisual : MonoBehaviour
    {
        private ParticleSystem _mist;
        private float _baseRate = 40f;
        private bool _inited;
        private Vector3 _basePos;

        private void Init()
        {
            if (_inited) return;
            _inited = true;
            _mist = GetComponent<ParticleSystem>();
            if (_mist != null) _baseRate = _mist.emission.rateOverTime.constant;
            _basePos = transform.localPosition;
        }

        private void Awake() { Init(); }

        public void Apply(in CloudPose p)
        {
            Init();
            float d = Mathf.Min(p.density, 1f);
            // cube-root-free and cheap: radius scales the whole cloud, density fades it in/out through scale
            transform.localScale = Vector3.one * Mathf.Max(0.0001f, p.radius * d);
            transform.localPosition = _basePos + Vector3.up * p.lift;
            if (_mist != null)
            {
                var em = _mist.emission;
                em.rateOverTime = _baseRate * Mathf.Max(0f, p.density);
            }
        }

        public EyeAnchor GetEyeAnchor()
        {
            Init();
            Vector3 pos = transform.parent != null ? transform.parent.position : transform.position;
            pos += Vector3.up * (0.5f + 0.12f);
            return new EyeAnchor { position = pos, rotation = Quaternion.identity, spacing = 0.22f, size = 1.25f, rimAlpha = 0.5f, color = Color.white };
        }
    }
}
