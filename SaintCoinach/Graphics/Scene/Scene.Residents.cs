#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Threading;

namespace SaintCoinach.Graphics.Scene;

using SaintCoinach.Graphics.Preview;
using Vector3 = System.Numerics.Vector3;

public sealed record ResidentActor(
    ScenePoint Point,
    string Name,
    Vector3 Label,
    Motion? Animation,
    string Pose
);

public sealed partial class Scene
{
    #region Fields

    readonly List<ResidentActor> residents = [];

    #endregion

    #region Properties

    public IEnumerable<IGrouping<string, ScenePoint>> ResidentLayers =>
        points.Where(p => p.Kind == "NPC" && p.Id != 0).GroupBy(p => p.Layer);

    public IReadOnlyList<ResidentActor> Residents => residents;
    public int ResidentsLoaded { get; private set; }
    public int ResidentsSkipped { get; private set; }

    #endregion

    // Populate only a newly selected scene. Never add actors to the shared map.
    public void AddResidents(
        IEnumerable<ScenePoint> locations,
        CharacterBuilder builder,
        CancellationToken token
    )
    {
        var models =
            new Dictionary<uint, (Scene? Scene, Motion? Animation, string Pose, string Name)>();
        int triangles = 0;
        foreach (var point in locations)
        {
            token.ThrowIfCancellationRequested();
            if (point.Kind != "NPC" || point.Id == 0)
                continue;
            if (!models.TryGetValue(point.Id, out var data))
            {
                try
                {
                    (data.Scene, data.Animation, data.Pose) = builder.Resident(point.Id, token);
                    data.Name = builder.ResidentName(point.Id);
                }
                catch (Exception e)
                    when (e is not (OperationCanceledException or OutOfMemoryException))
                {
                    missing.Add($"ENpcBase/{point.Id}   {e.Message}");
                }
                models[point.Id] = data;
            }
            var actor = data.Scene;
            if (
                actor == null
                || actor.Parts.Count == 0
                || !Matrix4x4.Invert(point.World, out var inverse)
            )
            {
                ResidentsSkipped++;
                continue;
            }
            if (triangles + actor.Triangles > 2_000_000)
            {
                Limited = true;
                ResidentsSkipped++;
                continue;
            }
            var normal = Matrix4x4.Transpose(inverse);
            var name = string.IsNullOrWhiteSpace(data.Name) ? $"ENpcBase #{point.Id}" : data.Name;
            var top = actor.Parts.SelectMany(part => part.Positions).Max(p => p.Y);
            var resident = new ResidentActor(
                point,
                name,
                Vector3.Transform(new Vector3(0, top + .16f, 0), point.World),
                data.Animation,
                data.Pose
            );
            residents.Add(resident);
            foreach (var part in actor.Parts)
            {
                var positions = part
                    .Positions.Select(v => Vector3.Transform(v, point.World))
                    .ToArray();
                var normals = part
                    .Normals.Select(v => Vector3.TransformNormal(v, normal))
                    .Select(v => v.LengthSquared() > 1e-10f ? Vector3.Normalize(v) : Vector3.UnitY)
                    .ToArray();
                Parts.Add(
                    part with
                    {
                        Positions = positions,
                        Normals = normals,
                        Resident = data.Animation == null ? null : resident,
                    }
                );
            }
            modelPaths.UnionWith(actor.ModelPaths);
            triangles += actor.Triangles;
            Triangles += actor.Triangles;
            ResidentsLoaded++;
        }
    }
}
