#nullable enable
using System;
using System.Numerics;
using SaintCoinach.Inspection;

namespace SaintCoinach.Graphics.Scene;

using Vector3 = System.Numerics.Vector3;

/// <summary>One controller per placement, shared by both door leaves and all detail levels.</summary>
public sealed class SceneDoorMotion
{
    #region Fields
    readonly SceneDoor door;
    readonly Matrix4x4 inversePlacement;
    readonly SceneTransform? parent;
    readonly bool initiallyOpen;
    bool nearby;
    float lastTime = float.NaN;
    #endregion

    #region Properties
    public float Fraction { get; private set; }
    public Vector3 Origin { get; }
    #endregion

    internal SceneDoorMotion(
        SceneDoor door,
        Matrix4x4 placement,
        SceneTransform? parent,
        DoorState initial
    )
    {
        this.door = door;
        this.parent = parent;
        Origin = placement.Translation;
        Matrix4x4.Invert(placement, out inversePlacement);
        initiallyOpen = initial == DoorState.Open;
        Fraction = initiallyOpen ? 1 : 0;
    }

    internal bool Controls(uint id) => id != 0 && (id == door.PanelA || id == door.PanelB);

    public void Update(Vector3? eye, float seconds)
    {
        if (eye == null || seconds < lastTime)
        {
            nearby = false;
            Fraction = initiallyOpen ? 1 : 0;
            lastTime = float.NaN;
            if (eye == null)
                return;
        }
        var camera = eye.Value;
        if (parent != null && Matrix4x4.Invert(parent.Delta(seconds), out var undo))
            camera = Vector3.Transform(camera, undo);
        var local = Vector3.Transform(camera, inversePlacement);
        // Preview proximity in group space. Hysteresis keeps a stationary camera at the edge stable.
        float distance = nearby ? 6 : 4;
        nearby =
            MathF.Abs(local.X) <= distance
            && MathF.Abs(local.Z) <= distance
            && local.Y >= -2
            && local.Y <= 6;
        float elapsed = float.IsFinite(lastTime) ? seconds - lastTime : 0;
        lastTime = seconds;
        float step = elapsed * 30 / Math.Max(1, door.DurationTicks);
        Fraction = initiallyOpen ? 1 : Math.Clamp(Fraction + (nearby ? step : -step), 0, 1);
    }

    internal Matrix4x4 Apply(uint id, Matrix4x4 pose)
    {
        if (Fraction == 0)
            return pose;
        // Inferred from paired hinge positions, sliding panels and vertical grilles in SCN1.
        // Keep the authored pivot and signed travel, including gates which retract downwards.
        float side = id == door.PanelA ? -1 : 1;
        float amount = Fraction * Fraction * (3 - 2 * Fraction);
        switch (door.Mode)
        {
            case DoorMotion.Swing:
                return Matrix4x4.CreateRotationY(side * door.AngleRadians * amount) * pose;
            case DoorMotion.Slide:
                pose.M41 += (door.PanelB == 0 ? 1 : side) * door.Travel * amount;
                break;
            case DoorMotion.Lift:
                pose.M42 += (door.PanelB != 0 && id == door.PanelB ? -1 : 1) * door.Travel * amount;
                break;
        }
        return pose;
    }
}
