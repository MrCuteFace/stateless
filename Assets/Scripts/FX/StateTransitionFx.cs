using System.Collections;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using Stateless.Cameras;
using Stateless.Player;

namespace Stateless.FX
{
    /// <summary>
    /// Signature state-shift feedback (PLAN 6.2): scale pop on the incoming visual, particle burst,
    /// floor ring, FOV kick, vignette pulse on forced shifts, refused-shift shake, landing squash,
    /// death burst and reversed respawn ring. Gameplay code never references this class.
    /// Sound hooks (T31): shift_solid/liquid/gas, deny, death.
    /// </summary>
    [DefaultExecutionOrder(100)]
    public class StateTransitionFx : MonoBehaviour
    {
        public static readonly Color SolidColor = new Color(1f, 0.608f, 0.184f);     // #FF9B2F
        public static readonly Color LiquidColor = new Color(0.145f, 0.784f, 0.949f); // #25C8F2
        public static readonly Color GasColor = new Color(0.714f, 0.549f, 1f);        // #B68CFF
        static readonly Color WireColor = new Color(1f, 0.882f, 0.29f);               // #FFE14A
        static readonly Color FrostColor = new Color(0.624f, 0.91f, 1f);              // #9FE8FF

        [SerializeField] private ParticleSystem burst;
        [SerializeField] private Material ringMaterial;
        [SerializeField] private float popDuration = 0.22f;
        [SerializeField] private float ringDuration = 0.30f;
        [SerializeField] private int burstCount = 28;
        [SerializeField] private int forcedBurstCount = 48;
        [SerializeField] private float fovKick = 2f;
        [SerializeField] private float fovKickDuration = 0.25f;

        private PlayerStateMachine _machine;
        private PlayerMotor _motor;
        private PlayerRespawn _respawn;
        private FollowCamera _cam;
        private Vignette _vignette;
        private float _vignetteBase;
        private Coroutine _vignetteRoutine;
        private Transform _ring;
        private MeshRenderer _ringRenderer;
        private MaterialPropertyBlock _mpb;
        private Coroutine _ringRoutine, _shakeRoutine, _squashRoutine;
        private Transform _popTarget, _shakeTarget;
        private Vector3 _shakeBase;
        private bool _dead;
        private PlayerMorph _morph;

        /// <summary>Colour of the edge, burst and ring of a shift: the form's accent, or the hazard colour on forced shifts (CHARACTER_PLAN 2.1).</summary>
        public static Color ShiftColor(MatterState next, bool forced)
        {
            if (!forced) return ColorOf(next);
            return next == MatterState.Gas ? WireColor : next == MatterState.Solid ? FrostColor : LiquidColor;
        }

        private void Awake()
        {
            _morph = GetComponent<PlayerMorph>();
            _machine = GetComponent<PlayerStateMachine>();
            _motor = GetComponent<PlayerMotor>();
            _respawn = GetComponent<PlayerRespawn>();
            _mpb = new MaterialPropertyBlock();
            BuildRing();
        }

        private void OnEnable()
        {
            if (_machine == null) _machine = GetComponent<PlayerStateMachine>();
            if (_motor == null) _motor = GetComponent<PlayerMotor>();
            if (_respawn == null) _respawn = GetComponent<PlayerRespawn>();
            _machine.StateChangedDetailed += OnShift;
            _machine.SwitchRefused += OnRefused;
            if (_motor != null) _motor.Landed += OnLanded;
            if (_respawn != null) { _respawn.Died += OnDied; _respawn.Respawned += OnRespawned; }
        }

        private void OnDisable()
        {
            if (_machine != null) { _machine.StateChangedDetailed -= OnShift; _machine.SwitchRefused -= OnRefused; }
            if (_motor != null) _motor.Landed -= OnLanded;
            if (_respawn != null) { _respawn.Died -= OnDied; _respawn.Respawned -= OnRespawned; }
        }

        public static Color ColorOf(MatterState s) =>
            s == MatterState.Solid ? SolidColor : s == MatterState.Liquid ? LiquidColor : GasColor;

        private Transform VisualOf(MatterState s) =>
            transform.Find(s == MatterState.Solid ? "Visual_Solid" : s == MatterState.Liquid ? "Visual_Liquid" : "Visual_Gas");

        // ---------------------------------------------------------------- shift
        private void OnShift(MatterState prev, MatterState next, bool forced)
        {
            if (_dead || (_respawn != null && _respawn.IsDying)) return; // respawn reset has its own effect

            if (_morph != null)
            {
                // PlayerMorph owns the pop, burst, sound, ring and the normal FOV kick (CHARACTER_PLAN 5.1); only hazard extras stay here.
                if (_cam == null) _cam = FindFirstObjectByType<FollowCamera>();
                if (forced)
                {
                    if (_cam != null) _cam.KickFov(fovKick, fovKickDuration);
                    PulseVignette(0.45f, 0.10f, 0.40f);
                }
                return;
            }

            Color c = ShiftColor(next, forced);
            Burst(transform.position + Vector3.up * 0.7f, c, forced ? forcedBurstCount : burstCount);
            PlayRing(c, 0.4f, 2.2f, ringDuration);
            Pop(VisualOf(next));
            if (_cam == null) _cam = FindFirstObjectByType<FollowCamera>();
            if (_cam != null) _cam.KickFov(fovKick, fovKickDuration);
            if (forced) PulseVignette(0.45f, 0.10f, 0.40f);
            SfxPlayer.Play(next == MatterState.Solid ? "shift_solid" : next == MatterState.Liquid ? "shift_liquid" : "shift_gas",
                           transform.position);
        }

        private void Pop(Transform t)
        {
            if (t == null) return;
            if (_popTarget != null && _popTarget != t) _popTarget.localScale = Vector3.one;
            _popTarget = t;
            if (_squashRoutine != null) StopCoroutine(_squashRoutine);
            _squashRoutine = StartCoroutine(PopRoutine(t));
        }

        private IEnumerator PopRoutine(Transform t)
        {
            float time = 0f;
            while (time < popDuration)
            {
                if (t == null) yield break;
                time += Time.deltaTime;
                float u = Mathf.Clamp01(time / popDuration);
                float s;
                if (u < 0.6f) { float k = u / 0.6f; k = 1f - (1f - k) * (1f - k); s = Mathf.Lerp(0.6f, 1.12f, k); }
                else { float k = (u - 0.6f) / 0.4f; k = k * k * (3f - 2f * k); s = Mathf.Lerp(1.12f, 1f, k); }
                t.localScale = Vector3.one * s;
                yield return null;
            }
            if (t != null) t.localScale = Vector3.one;
        }

        // ------------------------------------------------------------ particles / ring
        private void Burst(Vector3 centre, Color c, int count)
        {
            if (burst == null) return;
            var ep = new ParticleSystem.EmitParams();
            for (int i = 0; i < count; i++)
            {
                Vector3 dir = Random.onUnitSphere;
                dir.y = Mathf.Abs(dir.y) * 0.45f + 0.1f; // outward and upward, never into the floor
                ep.position = centre + dir * 0.1f;
                ep.velocity = dir.normalized * Random.Range(2.5f, 4.5f);
                ep.startLifetime = Random.Range(0.35f, 0.55f);
                ep.startSize = Random.Range(0.24f, 0.34f);
                ep.startColor = c;
                burst.Emit(ep, 1);
            }
        }

        private static Mesh _quad;
        private static Mesh Quad()
        {
            if (_quad != null) return _quad;
            _quad = new Mesh { name = "FxQuad" };
            _quad.vertices = new[] { new Vector3(-.5f, 0, -.5f), new Vector3(.5f, 0, -.5f), new Vector3(.5f, 0, .5f), new Vector3(-.5f, 0, .5f) };
            _quad.uv = new[] { new Vector2(0, 0), new Vector2(1, 0), new Vector2(1, 1), new Vector2(0, 1) };
            _quad.triangles = new[] { 0, 2, 1, 0, 3, 2, 0, 1, 2, 0, 2, 3 }; // double sided
            _quad.RecalculateNormals();
            return _quad;
        }

        private void BuildRing()
        {
            var go = new GameObject("FX_Ring");
            go.hideFlags = HideFlags.DontSave;
            go.AddComponent<MeshFilter>().sharedMesh = Quad();
            _ringRenderer = go.AddComponent<MeshRenderer>();
            _ringRenderer.sharedMaterial = ringMaterial;
            _ringRenderer.shadowCastingMode = ShadowCastingMode.Off;
            _ringRenderer.receiveShadows = false;
            _ringRenderer.enabled = false;
            _ring = go.transform;
        }

        private void OnDestroy() { if (_ring != null) Destroy(_ring.gameObject); }

        public void PlayRing(Color c, float from, float to, float duration)
        {
            if (_ring == null) return;
            if (_ringRoutine != null) StopCoroutine(_ringRoutine);
            _ringRoutine = StartCoroutine(RingRoutine(c, from, to, duration));
        }

        private IEnumerator RingRoutine(Color c, float from, float to, float duration)
        {
            _ringRenderer.enabled = true;
            bool reversed = from > to;
            for (float time = 0f; time < duration; time += Time.deltaTime)
            {
                float u = Mathf.Clamp01(time / duration);
                float k = 1f - (1f - u) * (1f - u);
                float d = Mathf.Lerp(from, to, k);
                _ring.position = new Vector3(transform.position.x, transform.position.y + 0.03f, transform.position.z);
                _ring.localScale = new Vector3(d, 1f, d);
                float a = reversed ? Mathf.Lerp(0.2f, 0.7f, u) : Mathf.Lerp(0.95f, 0f, u);
                var col = new Color(c.r, c.g, c.b, a);
                _mpb.SetColor("_BaseColor", col);
                _mpb.SetColor("_Color", col);
                _ringRenderer.SetPropertyBlock(_mpb);
                yield return null;
            }
            _ringRenderer.enabled = false;
        }

        // ------------------------------------------------------------ vignette
        private void PulseVignette(float peak, float up, float down)
        {
            if (_vignette == null)
            {
                var vol = FindFirstObjectByType<Volume>();
                if (vol == null || vol.profile == null || !vol.profile.TryGet(out _vignette)) return;
                _vignetteBase = _vignette.intensity.value;
            }
            if (_vignetteRoutine != null) StopCoroutine(_vignetteRoutine);
            _vignetteRoutine = StartCoroutine(VignetteRoutine(peak, up, down));
        }

        private IEnumerator VignetteRoutine(float peak, float up, float down)
        {
            float start = _vignette.intensity.value;
            for (float t = 0; t < up; t += Time.deltaTime) { _vignette.intensity.Override(Mathf.Lerp(start, peak, t / up)); yield return null; }
            for (float t = 0; t < down; t += Time.deltaTime) { _vignette.intensity.Override(Mathf.Lerp(peak, _vignetteBase, t / down)); yield return null; }
            _vignette.intensity.Override(_vignetteBase);
        }

        // ------------------------------------------------------------ refused / landing / death
        private void OnRefused(MatterState wanted)
        {
            SfxPlayer.Play("deny", transform.position);
            var eyes = GetComponentInChildren<PlayerEyes>(true);
            if (eyes != null) eyes.Express(EyeExpression.Squint);   // C16: refuse = squint 0.5 for 180 ms with the shake
            var t = VisualOf(_machine.CurrentState);
            if (t == null) return;
            if (_shakeRoutine != null) StopCoroutine(_shakeRoutine);
            _shakeRoutine = StartCoroutine(ShakeRoutine(t));
        }

        private IEnumerator ShakeRoutine(Transform t)
        {
            _shakeTarget = t;
            const float dur = 0.18f;
            float prevOffset = 0f;
            for (float time = 0; time < dur; time += Time.deltaTime)
            {
                if (t == null) yield break;
                float u = time / dur;
                float offset = Mathf.Sin(u * Mathf.PI * 6f) * 0.06f;
                // delta-based so controllers that move the visual (floor snap) keep working
                var p = t.localPosition; p.x += offset - prevOffset; t.localPosition = p;
                prevOffset = offset;
                yield return null;
            }
            if (t != null) { var p = t.localPosition; p.x -= prevOffset; t.localPosition = p; }
        }

        private void OnLanded(float impact)
        {
            if (impact <= 6f || _machine.CurrentState != MatterState.Solid) return;
            var t = VisualOf(MatterState.Solid);
            if (t == null) return;
            if (_squashRoutine != null) StopCoroutine(_squashRoutine);
            _squashRoutine = StartCoroutine(SquashRoutine(t));
            if (burst == null) return;
            var ep = new ParticleSystem.EmitParams();
            for (int i = 0; i < 10; i++)
            {
                float a = Random.value * Mathf.PI * 2f;
                var dir = new Vector3(Mathf.Cos(a), 0.15f, Mathf.Sin(a));
                ep.position = transform.position + dir * 0.25f + Vector3.up * 0.05f;
                ep.velocity = dir * Random.Range(1f, 2f);
                ep.startLifetime = Random.Range(0.3f, 0.5f);
                ep.startSize = Random.Range(0.16f, 0.24f);
                ep.startColor = new Color(0.8f, 0.82f, 0.85f, 0.7f);
                burst.Emit(ep, 1);
            }
        }

        private IEnumerator SquashRoutine(Transform t)
        {
            const float dur = 0.16f;
            var squash = new Vector3(1.12f, 0.85f, 1.12f);
            for (float time = 0; time < dur; time += Time.deltaTime)
            {
                if (t == null) yield break;
                float u = time / dur;
                t.localScale = Vector3.Lerp(squash, Vector3.one, u * u * (3f - 2f * u));
                yield return null;
            }
            if (t != null) t.localScale = Vector3.one;
        }

        private void OnDied(string message)
        {
            _dead = true;
            SfxPlayer.Play("death", transform.position);
            Burst(transform.position + Vector3.up * 0.7f, ColorOf(_machine.CurrentState), 40);
            if (_morph != null) return;   // PlayerMorph plays the Death track and hides the forms
            foreach (var s in new[] { MatterState.Solid, MatterState.Liquid, MatterState.Gas })
            {
                var v = VisualOf(s);
                if (v != null) v.gameObject.SetActive(false);
            }
        }

        private void OnRespawned()
        {
            _dead = false;
            if (_morph == null)
            {
                var v = VisualOf(_machine.CurrentState);
                if (v != null) { v.gameObject.SetActive(true); Pop(v); }
            }
            PlayRing(ColorOf(_machine.CurrentState), 2.2f, 0.4f, 0.3f);
        }
    }
}
