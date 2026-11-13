using UnityEngine;

namespace Stateless.FX
{
    /// <summary>
    /// C17: marks a thin TRIGGER collider as a surface the player's ground shadow may land on (PlayerGroundShadow ignores every other trigger).
    /// Used where the walkable visual has no solid collider of its own, e.g. the pressure-plate pad (the plate's only collider is a 1 m trigger box).
    /// Gameplay never reads it.
    /// </summary>
    public class ShadowSurface : MonoBehaviour { }
}
