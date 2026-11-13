using System.Collections.Generic;
using UnityEngine;

namespace Stateless.Cameras
{
    /// <summary>
    /// Marker for Puzzle-layer props (blast door, door-head lamps, ceiling fan) that must fade out of the
    /// camera's way exactly like Environment geometry does. CameraOccluderFade can't find them by physics
    /// (they are not on its mask, and several have no collider), so it tests their mesh renderer bounds
    /// against the same casts and fades them with the same rules and alpha (T37 P1/P2).
    /// </summary>
    public class FadeWithEnvironment : MonoBehaviour
    {
        private static readonly List<FadeWithEnvironment> Active = new List<FadeWithEnvironment>();
        public static IReadOnlyList<FadeWithEnvironment> All => Active;

        [Tooltip("E1: alpha this prop settles at when it veils the player. Negative = the occluder's markerFadedAlpha (practically invisible; doors, lamps). The ceiling fan stays a ghost so its on/off state still reads.")]
        [SerializeField] private float fadedAlpha = -1f;
        [Tooltip("E1: constant emission factor while faded (the fan's violet band is its on/off cue). Negative = emission follows the fade down to zero.")]
        [SerializeField] private float fadedEmission = -1f;

        [Tooltip("E1: bounds padding for the main camera-to-player test. Negative = the occluder's markerPadding. Wall signs use a small value so they only fade when they really cover the player.")]
        [SerializeField] private float padding = -1f;

        public float Padding => padding;
        public float FadedAlpha => fadedAlpha;
        public float FadedEmission => fadedEmission;

        private MeshRenderer[] _renderers;
        private Light[] _lights;

        /// <summary>E1: lights under this object (lamp accent lights); the fade switches them off while the props are hidden so a faded lamp does not still wash the player in green.</summary>
        public Light[] Lights
        {
            get
            {
                if (_lights == null) _lights = GetComponentsInChildren<Light>(true);
                return _lights;
            }
        }

        /// <summary>Mesh renderers under this object (particle renderers are deliberately excluded).</summary>
        public MeshRenderer[] Renderers
        {
            get
            {
                if (_renderers == null) _renderers = GetComponentsInChildren<MeshRenderer>(true);
                return _renderers;
            }
        }

        private void OnEnable() { _renderers = null; _lights = null; Active.Add(this); }
        private void OnDisable() { Active.Remove(this); }
    }
}
