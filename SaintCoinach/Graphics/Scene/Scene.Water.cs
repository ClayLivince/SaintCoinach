#nullable enable
using System;
using System.Linq;
using System.Numerics;
using SaintCoinach.Graphics.Preview;

namespace SaintCoinach.Graphics.Scene;

using Vector3 = System.Numerics.Vector3;

public sealed partial class Scene
{
    #region Fields
    private WaterSurface[]? waterSurfaces;
    private const float WaterPreviewDepth = 48;

    private readonly record struct WaterSurface(MeshData Mesh, Vector3 Min, Vector3 Max)
    {
        internal static WaterSurface Bounds(MeshData mesh)
        {
            var min = new Vector3(float.PositiveInfinity);
            var max = new Vector3(float.NegativeInfinity);
            foreach (var position in mesh.Positions)
            {
                min = Vector3.Min(min, position);
                max = Vector3.Max(max, position);
            }
            return new(mesh, min, max);
        }

        internal bool MayCover(Vector3 point, float maximumDepth) =>
            Mesh.Movement != null
            || point.X >= Min.X
                && point.X <= Max.X
                && point.Z >= Min.Z
                && point.Z <= Max.Z
                && point.Y < Max.Y
                && point.Y + maximumDepth > Min.Y;
    }
    #endregion

    /// <summary>Find the nearest rendered sheet above the eye, including sloping rivers.
    /// Water meshes are surfaces, not volumes. Avoid extending their footprint into deep interiors.</summary>
    public (StudioMaterial.WaterSettings Water, float Depth)? WaterAbove(
        Vector3 eye,
        Atmosphere? sky,
        float seconds
    )
    {
        waterSurfaces ??= Parts
            .Where(mesh => mesh.Surface is { Flowing: true, Water: not null })
            .Select(WaterSurface.Bounds)
            .ToArray();
        StudioMaterial.WaterSettings? water = null;
        float nearest = Underwater is { } settings
            ? Math.Clamp(settings.DepthStart + settings.DepthRange, WaterPreviewDepth, 500)
            : WaterPreviewDepth;
        foreach (var surface in waterSurfaces)
        {
            if (!surface.MayCover(eye, nearest))
                continue;
            var mesh = surface.Mesh;
            if (sky != null && mesh.Behaviour?.IsVisible(sky.WeatherId, sky.DaySeconds) == false)
                continue;
            var world = mesh.Movement?.Delta(seconds) ?? Matrix4x4.Identity;
            bool moved = !world.IsIdentity;
            Vector3 Point(int index)
            {
                var point = mesh.Positions[mesh.Indices[index]];
                return moved ? Vector3.Transform(point, world) : point;
            }
            for (int i = 0; i + 2 < mesh.Indices.Length; i += 3)
            {
                var first = Point(i);
                var second = Point(i + 1);
                var third = Point(i + 2);
                if (
                    eye.X < Math.Min(first.X, Math.Min(second.X, third.X))
                    || eye.X > Math.Max(first.X, Math.Max(second.X, third.X))
                    || eye.Z < Math.Min(first.Z, Math.Min(second.Z, third.Z))
                    || eye.Z > Math.Max(first.Z, Math.Max(second.Z, third.Z))
                )
                    continue;
                var edge = second - first;
                var other = third - first;
                var normal = Vector3.Cross(edge, other);
                if (
                    normal.Y * normal.Y < .25f * normal.LengthSquared()
                    || MathF.Abs(normal.Y) < 1e-8f
                )
                    continue;
                var relative = eye - first;
                float u = Vector3.Cross(relative, other).Y / normal.Y;
                float v = Vector3.Cross(edge, relative).Y / normal.Y;
                if (u < 0 || v < 0 || u + v > 1)
                    continue;
                float depth = u * edge.Y + v * other.Y - relative.Y;
                if (depth <= 0 || depth >= nearest)
                    continue;
                if (
                    depth > WaterPreviewDepth
                    && (Underwater == null || Math.Abs(eye.Y + depth - Underwater.Surface) > 2)
                )
                    continue;
                nearest = depth;
                water = mesh.Surface!.Water;
            }
        }
        return water == null ? null : (water, nearest);
    }
}
