using UnityEngine;
using Stateless.Player;

namespace Stateless.FX
{
    public enum MorphId { None = -1, SolidToLiquid, SolidToGas, LiquidToSolid, LiquidToGas, GasToSolid, GasToLiquid, Death, Reform }

    public struct RobotPose { public float presence, dissolve, axis, sag, puff, tintAmount, edgeWidth; public Vector3 scale; public Color tint, edge; }
    public struct BlobPose  { public float presence, alpha, lift, boil, evap, tintAmount; public Vector3 scale; public Color tint; }
    public struct CloudPose { public float presence, density, radius, lift, swirl, core, tintAmount; public Color tint; }
    /// <summary>w = anchor weights (Solid, Liquid, Gas), sum 1.</summary>
    public struct EyesPose  { public Vector3 w; public float open, size, glow; }

    /// <summary>Where one form wants the shared eye pair (CHARACTER_PLAN 2.3 / 5.5).</summary>
    public struct EyeAnchor
    {
        public Vector3 position; public Quaternion rotation; public float spacing, size, rimAlpha; public Color color;
        /// <summary>C16: rotation.forward = outward normal of the eye plane, rotation.up = its up. billboard = PlayerEyes faces the rendering camera itself (Gas), yawed toward <see cref="look"/>.</summary>
        public bool billboard; public Vector3 look;
    }

    /// <summary>Everything the four visuals need for one frame. Visuals hold no animation state of their own.</summary>
    public struct MorphFrame
    {
        public RobotPose robot; public BlobPose blob; public CloudPose cloud; public EyesPose eyes;

        /// <summary>Lerps every field, colours included.</summary>
        public static MorphFrame Lerp(in MorphFrame a, in MorphFrame b, float t)
        {
            t = Mathf.Clamp01(t);
            var f = new MorphFrame();
            f.robot.presence = Mathf.Lerp(a.robot.presence, b.robot.presence, t);
            f.robot.dissolve = Mathf.Lerp(a.robot.dissolve, b.robot.dissolve, t);
            f.robot.axis = Mathf.Lerp(a.robot.axis, b.robot.axis, t);
            f.robot.sag = Mathf.Lerp(a.robot.sag, b.robot.sag, t);
            f.robot.puff = Mathf.Lerp(a.robot.puff, b.robot.puff, t);
            f.robot.tintAmount = Mathf.Lerp(a.robot.tintAmount, b.robot.tintAmount, t);
            f.robot.edgeWidth = Mathf.Lerp(a.robot.edgeWidth, b.robot.edgeWidth, t);
            f.robot.scale = Vector3.Lerp(a.robot.scale, b.robot.scale, t);
            f.robot.tint = Color.Lerp(a.robot.tint, b.robot.tint, t);
            f.robot.edge = Color.Lerp(a.robot.edge, b.robot.edge, t);

            f.blob.presence = Mathf.Lerp(a.blob.presence, b.blob.presence, t);
            f.blob.alpha = Mathf.Lerp(a.blob.alpha, b.blob.alpha, t);
            f.blob.lift = Mathf.Lerp(a.blob.lift, b.blob.lift, t);
            f.blob.boil = Mathf.Lerp(a.blob.boil, b.blob.boil, t);
            f.blob.evap = Mathf.Lerp(a.blob.evap, b.blob.evap, t);
            f.blob.tintAmount = Mathf.Lerp(a.blob.tintAmount, b.blob.tintAmount, t);
            f.blob.scale = Vector3.Lerp(a.blob.scale, b.blob.scale, t);
            f.blob.tint = Color.Lerp(a.blob.tint, b.blob.tint, t);

            f.cloud.presence = Mathf.Lerp(a.cloud.presence, b.cloud.presence, t);
            f.cloud.density = Mathf.Lerp(a.cloud.density, b.cloud.density, t);
            f.cloud.radius = Mathf.Lerp(a.cloud.radius, b.cloud.radius, t);
            f.cloud.lift = Mathf.Lerp(a.cloud.lift, b.cloud.lift, t);
            f.cloud.swirl = Mathf.Lerp(a.cloud.swirl, b.cloud.swirl, t);
            f.cloud.core = Mathf.Lerp(a.cloud.core, b.cloud.core, t);
            f.cloud.tintAmount = Mathf.Lerp(a.cloud.tintAmount, b.cloud.tintAmount, t);
            f.cloud.tint = Color.Lerp(a.cloud.tint, b.cloud.tint, t);

            f.eyes.w = Vector3.Lerp(a.eyes.w, b.eyes.w, t);
            f.eyes.open = Mathf.Lerp(a.eyes.open, b.eyes.open, t);
            f.eyes.size = Mathf.Lerp(a.eyes.size, b.eyes.size, t);
            f.eyes.glow = Mathf.Lerp(a.eyes.glow, b.eyes.glow, t);
            return f;
        }

        public float PresenceOf(MatterState s) =>
            s == MatterState.Solid ? robot.presence : s == MatterState.Liquid ? blob.presence : cloud.presence;
    }

    public enum MorphEventKind { Sfx, FovKick, Ring, Burst, Clip }

    /// <summary>
    /// One scripted beat of a track. Field use per kind:
    /// Sfx: id = SfxPlayer id, a = volume (0 = 1).
    /// FovKick: a = degrees, b = duration seconds.
    /// Ring: a = from diameter, b = to diameter, count = duration in ms. Colour is the shift colour (hazard colour when forced).
    /// Burst: id = Droplets | SplatDrops | Steam | Bubbles | Sparks | Rain | Dust, count = particles. Colour is the shift colour.
    /// Clip: id = animator state, a = crossfade seconds, b = start normalised time.
    /// <c>always</c> events still fire when an interruption starts the track part-way past them.
    /// </summary>
    public struct MorphEvent
    {
        public float timeMs; public MorphEventKind kind; public string id; public float a, b; public int count; public bool always;
    }
}
