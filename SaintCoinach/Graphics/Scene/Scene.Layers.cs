#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Threading;
using SaintCoinach.Inspection;

namespace SaintCoinach.Graphics.Scene;

using SaintCoinach.Graphics.Preview;
using Vector3 = System.Numerics.Vector3;

public readonly record struct Festival(ushort Id, ushort Phase)
{
    public bool Includes(Festival layer) =>
        layer.Id == 0 || layer.Id == Id && (Phase == 0 || layer.Phase == Phase);

    public override string ToString() =>
        Id == 0 ? "Base layers" : $"Festival {Id}" + (Phase == 0 ? "" : $" / {Phase}");
}

public sealed record ScenePoint(
    string Layer,
    string Kind,
    uint Id,
    string Name,
    Vector3 Position,
    string? Path = null
)
{
    #region Properties

    public Inspection.ObjectBehaviour? Behaviour { get; init; }
    public Inspection.LayerData.Sound? Sound { get; init; }
    public SceneLamp? Lamp { get; init; }
    public bool AutoPlay { get; init; }
    public Matrix4x4 World { get; init; }
    public System.Numerics.Vector4 Color { get; init; }
    public SceneTransform? Motion { get; init; }

    #endregion
}

public sealed class SceneTransform
{
    #region Fields

    readonly Matrix4x4 local,
        parent,
        inverse;
    readonly SceneTransform? ancestor;
    readonly SceneDoorMotion? door;
    readonly SceneMovement movement;
    readonly uint id;

    #endregion

    internal SceneTransform(
        Matrix4x4 local,
        Matrix4x4 parent,
        SceneTransform? ancestor,
        SceneMovement movement,
        uint id,
        SceneDoorMotion? door = null
    )
    {
        this.local = local;
        this.parent = parent;
        this.ancestor = ancestor;
        this.movement = movement;
        this.id = id;
        this.door = door;
        Matrix4x4.Invert(local * parent, out inverse);
    }

    // Vertices are already in world space. Apply only the difference from the initial pose.
    public SceneDoorMotion? Door => door ?? ancestor?.Door;

    private Matrix4x4 Sample(float seconds)
    {
        var pose = movement.Sample(id, seconds, local);
        return door?.Apply(id, pose) ?? pose;
    }

    public Matrix4x4 Delta(float seconds) =>
        inverse * Sample(seconds) * parent * (ancestor?.Delta(seconds) ?? Matrix4x4.Identity);
}

public sealed partial class Scene
{
    #region Fields

    IO.PackCollection? worldPacks;
    readonly Dictionary<string, Festival> festivals = [];
    readonly HashSet<string> hiddenLayers = [];
    readonly List<ScenePoint> points = [];
    readonly List<SceneDoorMotion> doors = [];
    public IReadOnlyList<SceneDoorMotion> Doors => doors;

    #endregion
    #region Properties

    public IReadOnlyList<ScenePoint> Points => points;
    public IReadOnlyList<ScenePoint> Markers { get; private set; } = [];

    #endregion

    public Festival FestivalOf(string layer) => festivals.GetValueOrDefault(layer);

    public IEnumerable<Festival> Festivals =>
        festivals.Values.Where(f => f.Id != 0).Distinct().OrderBy(f => f.Id).ThenBy(f => f.Phase);
    int? movingInstances;
    public IEnumerable<string> MovingModels =>
        placements.Where(p => p.Motion != null).Select(p => p.File.Path).Distinct();
    public int MovingInstances => movingInstances ??= placements.Count(p => p.Motion != null);
    SceneTransform? movement;

    public Scene SelectFestival(
        Festival? festival,
        bool showPoints,
        CancellationToken token,
        string? layer = null
    ) => SelectFestivals(festival.HasValue ? [festival.Value] : null, showPoints, token, layer);

    public Scene SelectFestivals(
        IReadOnlyList<Festival>? selected,
        bool showPoints,
        CancellationToken token,
        string? layer = null,
        bool collision = false,
        bool copy = false,
        IReadOnlySet<string>? included = null,
        IReadOnlySet<string>? markerKinds = null,
        bool allowEnvironmentOnly = false
    )
    {
        if (
            included == null
            && !copy
            && !collision
            && selected == null
            && !showPoints
            && layer == null
        )
            return this;
        bool Include(string key)
        {
            if (included != null)
                return included.Contains(key);
            if (layer != null && key != layer)
                return false;
            if (selected == null)
                return true;
            if (hiddenLayers.Contains(key))
                return false;
            var entry = FestivalOf(key);
            return entry.Id == 0 || selected.Any(f => f.Includes(entry));
        }
        var scene = new Scene
        {
            territory = true,
            FullGeometry = FullGeometry,
            WeatherData = WeatherData,
            SoundEnvironment = SoundEnvironment,
            Underwater = Underwater,
            Ambient = Ambient,
            Limited = Limited,
            worldPacks = worldPacks,
            Grass = layer == null && Include("Terrain") ? Grass : null,
            grassRoot = grassRoot,
            collisionRoot = collisionRoot,
            tiles = tiles,
            showCollision = collision,
        };
        foreach (var group in layers.Where(g => Include(g.Key)))
        {
            token.ThrowIfCancellationRequested();
            scene.layers[group.Key] = group.Value;
            scene.festivals[group.Key] = FestivalOf(group.Key);
            scene.Parts.AddRange(group.Value);
        }
        scene.doors.AddRange(doors);
        scene.points.AddRange(points.Where(point => Include(point.Layer)));
        if (showPoints || scene.Parts.Count == 0 && included != null)
            scene.AddMarkers(token, showPoints ? markerKinds : null);
        // A marker filter may legitimately hide all points in a custom selection.
        // Keep the selection so independent NPC overlays can still be added.
        if (
            !allowEnvironmentOnly
            && scene.Parts.Count == 0
            && (included == null || scene.points.Count == 0)
        )
            throw new InvalidOperationException(
                "No visible meshes. Enable points or choose another layer."
            );
        scene.placements.AddRange(placements.Where(p => Include(p.Layer)));
        foreach (var placement in scene.placements)
            scene.modelPaths.Add(placement.File.Path);
        scene.Triangles = scene.Parts.Sum(mesh => mesh.Indices.Length / 3);
        scene.materialClients.UnionWith(materialClients);
        scene.missing.UnionWith(missing);
        scene.min = min;
        scene.max = max;
        scene.focus = focus;
        scene.frameSize = frameSize;
        return scene;
    }

    void AddMarkers(CancellationToken token, IReadOnlySet<string>? kinds = null)
    {
        Vector3[] corners =
        [
            Vector3.UnitY,
            Vector3.UnitX,
            Vector3.UnitZ,
            -Vector3.UnitX,
            -Vector3.UnitZ,
            -Vector3.UnitY,
        ];
        ushort[] triangles =
        [
            0,
            2,
            1,
            0,
            3,
            2,
            0,
            4,
            3,
            0,
            1,
            4,
            5,
            1,
            2,
            5,
            2,
            3,
            5,
            3,
            4,
            5,
            4,
            1,
        ];
        Markers = points.Where(point => kinds == null || kinds.Contains(point.Kind)).ToArray();
        foreach (var group in Markers.GroupBy(point => point.Kind))
        {
            byte[] color = group.Key switch
            {
                "BattleNpc" => [64, 65, 255, 255],
                "Sound" => [255, 135, 75, 255],
                "Gathering" => [75, 220, 175, 255],
                "FateRange" or "EventRange" => [245, 110, 195, 255],
                "Light" => [40, 200, 255, 255],
                "VFX" => [255, 70, 205, 255],
                "NPC" => [100, 255, 80, 255],
                _ => [255, 210, 35, 255],
            };
            var marker = new StudioMaterial(
                "marker/" + group.Key,
                "bgnolighting.shpk",
                new(1, 1, color),
                null,
                false
            );
            // Keep a layer of thousands of markers within the 16-bit index limit.
            foreach (var batch in group.Chunk(4096))
            {
                token.ThrowIfCancellationRequested();
                var positions = new Vector3[batch.Length * corners.Length];
                var normals = new Vector3[positions.Length];
                var indices = new ushort[batch.Length * triangles.Length];
                for (int i = 0; i < batch.Length; i++)
                {
                    int start = i * corners.Length;
                    for (int j = 0; j < corners.Length; j++)
                    {
                        normals[start + j] = corners[j];
                        positions[start + j] = batch[i].Position + corners[j] * .32f;
                    }
                    for (int j = 0; j < triangles.Length; j++)
                        indices[i * triangles.Length + j] = (ushort)(start + triangles[j]);
                }
                Parts.Add(
                    new(
                        positions,
                        normals,
                        new System.Numerics.Vector2[positions.Length],
                        indices,
                        marker
                    )
                );
            }
        }
    }
}
