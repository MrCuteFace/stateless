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

        private MeshRenderer[] _renderers;

        /// <summary>Mesh renderers under this object (particle renderers are deliberately excluded).</summary>
        public MeshRenderer[] Renderers
        {
            get
            {
                if (_renderers == null) _renderers = GetComponentsInChildren<MeshRenderer>(true);
                return _renderers;
            }
        }

        private void OnEnable() { _renderers = null; Active.Add(this); }
        private void OnDisable() { Active.Remove(this); }
    }
}
