using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Stateless.Cameras
{
    /// <summary>
    /// Fades whatever geometry sits between the camera and the player, so the 3/4 view
    /// never loses the character behind a wall.
    ///
    /// The Junction Room is a sealed box with 7m walls, so from most positions the
    /// camera is looking through at least one of them. The alternative fix — pulling the
    /// camera in until it clears the obstruction — would fight FollowCamera's damping and
    /// break the fixed yaw that PlayerMotor's world-axis input mapping depends on
    /// (FollowCamera's "Fixed yaw" note). So the occluders move out of the way instead of
    /// the camera.
    ///
    /// Two things a naive "just set the alpha" misses:
    /// 1. URP's Lit shader ignores _BaseColor's alpha entirely while its surface type is
    ///    Opaque. Fading needs a genuinely transparent material, so each source material
    ///    gets one transparent twin built at runtime.
    /// 2. Because that twin is shared by every renderer using the same source material,
    ///    per-renderer alpha has to come from a MaterialPropertyBlock — otherwise fading
    ///    one wall fades every wall cut from the same material.
    ///
    /// Fades are exponential (k = 1 - exp(-rate * dt)) so they stay frame-rate
    /// independent, matching FollowCamera and PlayerMotor.
    /// </summary>
    public class CameraOccluderFade : MonoBehaviour
    {
        [SerializeField] private Transform target;

        [Header("Detection")]
        [Tooltip("Radius of the cast from camera to player. Deliberately thin: a fat cast also catches walls merely standing beside the player, which reads as surfaces dissolving for no reason.")]
        [SerializeField] private float castRadius = 0.15f;
        [Tooltip("Stop the cast short of the player by this much, so the surface being leaned on is never itself treated as the thing hiding them.")]
        [SerializeField] private float playerClearance = 0.3f;
        [Tooltip("Aim the cast at the player's chest rather than the feet, so the floor underfoot is never treated as an occluder.")]
        [SerializeField] private float targetHeightOffset = 0.9f;
        [SerializeField] private LayerMask occluderMask = ~0;

        [Tooltip("FadeWithEnvironment props (blast doors, door-head lamps, fans) are tested against the camera-to-player cast with this extra margin around their bounds (look-ahead casts use none, so a chamber's own exit door doesn't fade while observing), because they hide the player by overlapping on screen, not only by sitting exactly on the line.")]
        [SerializeField] private float markerPadding = 1.4f;

        [Header("Observation (look-ahead)")]
        [Tooltip("Also fade walls between the camera and points further north, so the player can observe the far half of a chamber before acting (GDD: Observe, Formulate, Execute).")]
        [SerializeField] private bool observeAhead = true;
        [Tooltip("How far north of the player the observation points sit, clamped inside the current chamber.")]
        [SerializeField] private float observeDistance = 6f;
        [Tooltip("Keep observation points this far inside the chamber's north wall so that wall (and the next room behind it) never fades.")]
        [SerializeField] private float northMargin = 1.5f;
        [Tooltip("Lateral observation points, as x offsets from the chamber centre.")]
        [SerializeField] private float[] observeX = { -4f, 0f, 4f };
        [Tooltip("Heights of the observation points: floor-level props and raised props (levers on pedestals/lofts).")]
        [SerializeField] private float[] observeY = { 1.0f, 3.3f };

        [Tooltip("E1: below this alpha a FadeWithEnvironment renderer is switched off outright (forceRenderingOff). Lamps drive emission through a property block that the material fade cannot scale, so they kept glowing over the player at alpha 0.03.")]
        [SerializeField] private float markerHideBelow = 0.08f;

        [Header("Fade")]
        [Tooltip("E1: alpha FadeWithEnvironment props (blast door, door-head lamps, fan) settle at. Near zero so a previous chamber's door frame and lamps do not veil the player at spawn; emission is scaled down with the alpha (a transparent Lit material still adds its full emission otherwise, which is what made the lamps glow over the robot).")]
        [Range(0f, 1f)][SerializeField] private float markerFadedAlpha = 0.03f;
        [Tooltip("Alpha an occluding surface settles at. Low enough to read the character through, high enough that the wall still reads as a wall.")]
        [Range(0f, 1f)][SerializeField] private float fadedAlpha = 0.08f;
        [Tooltip("Fade-out rate. Faster than the return so the character is never briefly lost behind a wall the camera just swung behind.")]
        [SerializeField] private float fadeOutRate = 14f;
        [Tooltip("Fade-back-in rate. Slower, so walls don't pop opaque the instant the player clears them.")]
        [SerializeField] private float fadeInRate = 6f;

        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");
        private static readonly int SurfaceId = Shader.PropertyToID("_Surface");
        private static readonly int BlendId = Shader.PropertyToID("_Blend");
        private static readonly int SrcBlendId = Shader.PropertyToID("_SrcBlend");
        private static readonly int DstBlendId = Shader.PropertyToID("_DstBlend");
        private static readonly int ZWriteId = Shader.PropertyToID("_ZWrite");

        /// <summary>One faded renderer's bookkeeping: what it looked like opaque, and where its alpha currently is.</summary>
        private class Occluder
        {
            public Renderer Renderer;
            public Material[] Opaque;
            public Material[] Faded;
            public Color[] BaseColors;
            public float Alpha = 1f;
            public bool HitThisFrame;
            public bool Swapped;
            /// <summary>Marker props: private twin materials (no property block), alpha and emission written per material.</summary>
            public bool PerRenderer;
            public Light[] Lights;
            public bool Hidden;
            public float MinAlpha;
            public float FadedEmission = -1f;
        }

        private readonly Dictionary<Renderer, Occluder> _occluders = new Dictionary<Renderer, Occluder>();
        private readonly Dictionary<Material, Material> _twins = new Dictionary<Material, Material>();
        private readonly Dictionary<Renderer, Material[]> _privateTwins = new Dictionary<Renderer, Material[]>();
        private readonly List<Renderer> _finished = new List<Renderer>();
        private readonly RaycastHit[] _hits = new RaycastHit[32];
        private MaterialPropertyBlock _block;
        private Transform _root;

        private void Awake()
        {
            _block = new MaterialPropertyBlock();
            if (target != null) _root = target.root;
        }

        // LateUpdate, and ordered after FollowCamera by running the cast from the
        // camera's already-updated position — fading against last frame's position
        // would lag visibly during fast Gas drift.
        private void LateUpdate()
        {
            if (target == null) return;

            foreach (var kv in _occluders) kv.Value.HitThisFrame = false;

            MarkOccluders();

            float dt = Time.deltaTime;
            _finished.Clear();

            foreach (var kv in _occluders)
            {
                Occluder occ = kv.Value;
                if (occ.Renderer == null) { _finished.Add(kv.Key); continue; }

                float goal = occ.HitThisFrame ? (occ.PerRenderer ? occ.MinAlpha : fadedAlpha) : 1f;
                float rate = occ.HitThisFrame ? fadeOutRate : fadeInRate;
                occ.Alpha = Mathf.Lerp(occ.Alpha, goal, 1f - Mathf.Exp(-rate * dt));

                // Fully opaque again and nothing is blocking it: hand the renderer its
                // original materials back and stop tracking it entirely.
                if (!occ.HitThisFrame && occ.Alpha > 0.995f)
                {
                    Restore(occ);
                    _finished.Add(kv.Key);
                    continue;
                }

                Apply(occ);
            }

            for (int i = 0; i < _finished.Count; i++) _occluders.Remove(_finished[i]);
        }

        private void MarkOccluders()
        {
            Vector3 origin = transform.position;
            Vector3 aim = target.position + Vector3.up * targetHeightOffset;
            Vector3 delta = aim - origin;
            float distance = delta.magnitude;
            if (distance < 0.01f) return;

            // Only the stretch that can actually hide the player: stopping short of them
            // keeps the wall they are pressed against out of the results, and the thin
            // radius keeps walls merely flanking them out too. Both were false positives
            // with a wide cast run all the way to the chest.
            float span = distance - playerClearance;
            if (span <= 0f) return;

            CastAndMark(origin, delta / distance, span, markerPadding);
            if (observeAhead) MarkObservationOccluders(origin);
        }

        private void MarkObservationOccluders(Vector3 origin)
        {
            float playerZ = target.position.z;
            float aimZ = playerZ - observeDistance;
            float centerX = 0f;
            var mgr = Stateless.World.ChamberManager.Instance;
            if (mgr != null && mgr.TryGetCurrentFrame(out float cx, out float southZ, out float northZ))
            {
                centerX = cx;
                aimZ = Mathf.Max(aimZ, northZ + northMargin);
                // Player is outside this chamber's frame (e.g. mid-transition): don't look ahead.
                if (playerZ > southZ + 1f || playerZ < northZ - 1f) return;
            }
            // Already (nearly) at the far end: nothing further to observe.
            if (aimZ > playerZ - 1.5f) return;

            for (int xi = 0; xi < observeX.Length; xi++)
            {
                for (int yi = 0; yi < observeY.Length; yi++)
                {
                    Vector3 aim = new Vector3(centerX + observeX[xi], observeY[yi], aimZ);
                    Vector3 d = aim - origin;
                    float dist = d.magnitude;
                    if (dist < 0.5f) continue;
                    CastAndMark(origin, d / dist, dist - 0.1f, 0f);
                }
            }
        }

        private void CastAndMark(Vector3 origin, Vector3 dir, float span, float markerPad)
        {
            int count = Physics.SphereCastNonAlloc(
                origin, castRadius, dir, _hits, span,
                occluderMask, QueryTriggerInteraction.Ignore);

            MarkMarkers(origin, dir, span, markerPad);

            for (int i = 0; i < count; i++)
            {
                var r = _hits[i].collider.GetComponent<Renderer>();
                // Collider-only geometry (the invisible ceiling) and the player's own
                // visuals are both correctly skipped here.
                if (r == null) continue;
                if (_root != null && _hits[i].collider.transform.root == _root) continue;

                Occluder occ;
                if (!_occluders.TryGetValue(r, out occ))
                {
                    occ = Build(r);
                    if (occ == null) continue;
                    _occluders.Add(r, occ);
                }
                occ.HitThisFrame = true;
            }
        }

        /// <summary>Same cast, tested against the bounds of FadeWithEnvironment props (no collider needed).</summary>
        private void MarkMarkers(Vector3 origin, Vector3 dir, float span, float pad)
        {
            var all = FadeWithEnvironment.All;
            var ray = new Ray(origin, dir);
            for (int m = 0; m < all.Count; m++)
            {
                var rs = all[m].Renderers;
                for (int k = 0; k < rs.Length; k++)
                {
                    var r = rs[k];
                    if (r == null || !r.enabled) continue;
                    Bounds b = r.bounds;
                    float padHere = pad > 0f && all[m].Padding >= 0f ? all[m].Padding : pad;
                    b.Expand((castRadius + padHere) * 2f);
                    if (!b.Contains(origin) && !(b.IntersectRay(ray, out float d) && d <= span)) continue;

                    Occluder occ;
                    if (!_occluders.TryGetValue(r, out occ))
                    {
                        occ = Build(r, true);
                        if (occ == null) continue;
                        occ.Lights = all[m].Lights;
                        occ.MinAlpha = all[m].FadedAlpha >= 0f ? all[m].FadedAlpha : markerFadedAlpha;
                        occ.FadedEmission = all[m].FadedEmission;
                        _occluders.Add(r, occ);
                    }
                    occ.HitThisFrame = true;
                }
            }
        }

        private Occluder Build(Renderer r, bool perRenderer = false)
        {
            var opaque = r.sharedMaterials;
            if (opaque == null || opaque.Length == 0) return null;

            var faded = new Material[opaque.Length];
            var colors = new Color[opaque.Length];
            for (int i = 0; i < opaque.Length; i++)
            {
                if (opaque[i] == null) return null;
                faded[i] = perRenderer ? null : TransparentTwin(opaque[i]);
                colors[i] = opaque[i].HasProperty(BaseColorId)
                    ? opaque[i].GetColor(BaseColorId)
                    : Color.white;
            }

            if (perRenderer)
            {
                Material[] own;
                if (!_privateTwins.TryGetValue(r, out own) || own == null || own.Length != opaque.Length || own[0] == null)
                {
                    own = new Material[opaque.Length];
                    for (int i = 0; i < opaque.Length; i++) own[i] = MakeTransparent(opaque[i]);
                    _privateTwins[r] = own;
                }
                faded = own;
            }
            return new Occluder { Renderer = r, Opaque = opaque, Faded = faded, BaseColors = colors, PerRenderer = perRenderer };
        }

        /// <summary>
        /// One transparent copy per source material, created lazily and shared. Per-renderer
        /// alpha comes from the property block in Apply, not from these.
        /// </summary>
        private Material TransparentTwin(Material source)
        {
            Material twin;
            if (_twins.TryGetValue(source, out twin) && twin != null) return twin;

            twin = MakeTransparent(source);
            _twins[source] = twin;
            return twin;
        }

        private static Material MakeTransparent(Material source)
        {
            var twin = new Material(source) { name = source.name + " (Faded)" };
            twin.SetFloat(SurfaceId, 1f); // URP: 0 = Opaque, 1 = Transparent
            twin.SetFloat(BlendId, 0f);   // Alpha blend
            twin.SetInt(SrcBlendId, (int)BlendMode.SrcAlpha);
            twin.SetInt(DstBlendId, (int)BlendMode.OneMinusSrcAlpha);
            twin.SetFloat(ZWriteId, 0f);
            twin.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            twin.DisableKeyword("_ALPHATEST_ON");
            twin.DisableKeyword("_ALPHAPREMULTIPLY_ON");
            twin.renderQueue = (int)RenderQueue.Transparent;
            return twin;
        }

        private void Apply(Occluder occ)
        {
            if (!occ.Swapped)
            {
                occ.Renderer.sharedMaterials = occ.Faded;
                occ.Swapped = true;
            }

            if (occ.PerRenderer)
            {
                bool hide = occ.Alpha < markerHideBelow;
                if (hide != occ.Hidden)
                {
                    occ.Hidden = hide;
                    occ.Renderer.forceRenderingOff = hide;
                    if (occ.Lights != null)
                        for (int i = 0; i < occ.Lights.Length; i++)
                            if (occ.Lights[i] != null) occ.Lights[i].enabled = !hide && occ.Lights[i].intensity > 0.01f;
                }
                // Each slot keeps its own colour, and live emission (lamps, fan band) is mirrored from the real material.
                for (int i = 0; i < occ.Faded.Length; i++)
                {
                    var src = occ.Opaque[i];
                    if (src == null || occ.Faded[i] == null) continue;
                    Color bc = src.HasProperty(BaseColorId) ? src.GetColor(BaseColorId) : Color.white;
                    occ.Faded[i].SetColor(BaseColorId, new Color(bc.r, bc.g, bc.b, occ.Alpha));
                    // Emission follows the fade (squared, so a half-faded lamp is already dim), or it blooms over the player.
                    float em = occ.FadedEmission >= 0f ? Mathf.Lerp(occ.FadedEmission, 1f, Mathf.InverseLerp(occ.MinAlpha, 1f, occ.Alpha)) : Mathf.Clamp01((occ.Alpha - occ.MinAlpha) / Mathf.Max(0.0001f, 1f - occ.MinAlpha));
                    if (src.HasProperty(EmissionColorId)) occ.Faded[i].SetColor(EmissionColorId, src.GetColor(EmissionColorId) * (em * em));
                }
                return;
            }

            occ.Renderer.GetPropertyBlock(_block);
            Color c = occ.BaseColors[0];
            _block.SetColor(BaseColorId, new Color(c.r, c.g, c.b, occ.Alpha));
            occ.Renderer.SetPropertyBlock(_block);
        }

        private void Restore(Occluder occ)
        {
            if (occ.Renderer == null) return;
            if (occ.Hidden)
            {
                occ.Hidden = false;
                occ.Renderer.forceRenderingOff = false;
                if (occ.Lights != null)
                    for (int i = 0; i < occ.Lights.Length; i++)
                        if (occ.Lights[i] != null) occ.Lights[i].enabled = occ.Lights[i].intensity > 0.01f;
            }
            if (!occ.PerRenderer) occ.Renderer.SetPropertyBlock(null);
            if (occ.Swapped)
            {
                occ.Renderer.sharedMaterials = occ.Opaque;
                occ.Swapped = false;
            }
        }

        private void OnDisable()
        {
            foreach (var kv in _occluders) Restore(kv.Value);
            _occluders.Clear();
        }

        private void OnDestroy()
        {
            // Runtime-created materials aren't owned by the asset database, so they leak
            // if nobody destroys them.
            foreach (var kv in _twins)
            {
                if (kv.Value != null) Destroy(kv.Value);
            }
            _twins.Clear();
            foreach (var kv in _privateTwins)
                if (kv.Value != null) foreach (var m in kv.Value) if (m != null) Destroy(m);
            _privateTwins.Clear();
        }
    }
}
