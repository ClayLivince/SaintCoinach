#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Threading;

namespace SaintCoinach.Graphics.Scene;

using SaintCoinach.Graphics.Preview;
using Vector3 = System.Numerics.Vector3;

public sealed partial class Scene
{
    string currentLayer = "Terrain";
    private Inspection.ObjectBehaviour? currentBehaviour;
    private float currentVisibility = 1;

    sealed record Placement(
        ModelFile File,
        Matrix4x4 Transform,
        MeshData[] Original,
        Vector3 Min,
        Vector3 Max,
        string Layer,
        SceneTransform? Motion,
        float SkyVisibility,
        Inspection.ObjectBehaviour? Behaviour
    );

    #region Properties

    public int PlacementCount => placements.Count;
    public int DeferredCount => placements.Count(p => p.Original.Length == 0);

    #endregion

    void RegisterDeferred(ModelFile file, Matrix4x4 transform)
    {
        var point = transform.Translation;
        placements.Add(
            new(
                file,
                transform,
                [],
                point,
                point,
                currentLayer,
                movement,
                currentVisibility,
                currentBehaviour
            )
        );
    }

    #region Fields

    readonly List<Placement> placements = [];
    bool closeUp;
    Func<bool>? sliceExpired;
    bool waitingForMaps;
    MeshData[] fallbackParts = [];

    #endregion

    void RegisterPlacement(ModelFile file, Matrix4x4 transform, int start)
    {
        if (start == Parts.Count)
            return;
        var source = Parts.GetRange(start, Parts.Count - start).ToArray();
        Vector3 lo = new(float.MaxValue),
            hi = new(float.MinValue);
        foreach (var mesh in source)
        foreach (var v in mesh.Positions)
        {
            lo = Vector3.Min(lo, v);
            hi = Vector3.Max(hi, v);
        }
        placements.Add(
            new(
                file,
                transform,
                source,
                lo,
                hi,
                currentLayer,
                movement,
                currentVisibility,
                currentBehaviour
            )
        );
    }

    // Per viewport. Never modify the base scene, layer selection or exported geometry.
    public sealed partial class DetailView(Scene source)
    {
        #region Fields

        Dictionary<Placement, MeshData[]> resident = [];
        readonly Dictionary<string, StudioMaterial?> decoded = new(
            StringComparer.OrdinalIgnoreCase
        );
        readonly HashSet<Placement> unavailable = [];
        HashSet<Placement> partials = [];

        #endregion

        #region Properties

        public int Count => resident.Count + GrassMeshes + CollisionMeshes;
        public bool Pending { get; private set; }
        public Action<string>? Trace { get; set; }

        #endregion

        public MeshData[] Update(Vector3 eye, CancellationToken ct) => Update(eye, ct, 0);

        public MeshData[] Update(Vector3 eye, CancellationToken ct, int sliceMilliseconds)
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            Pending = false;
            bool changed = false;
            var next = new Dictionary<Placement, MeshData[]>();
            var unfinished = new HashSet<Placement>();
            float Distance(Placement placement) =>
                Vector3.DistanceSquared(eye, Vector3.Clamp(eye, placement.Min, placement.Max));
            var candidates = source
                .placements.Select(p => (p, d: Distance(p)))
                .Where(x => x.d <= (resident.ContainsKey(x.p) ? 384 * 384 : 256 * 256))
                .OrderBy(x => Math.Max(0, MathF.Sqrt(x.d) - (resident.ContainsKey(x.p) ? 24 : 0)))
                .ThenBy(x => x.d)
                .Take(8192);
            var fine = new Scene { territory = true, closeUp = true };
            int initial = decoded.Count;
            bool Expired() =>
                sliceMilliseconds > 0
                && (changed || fine.textures.Count > initial)
                && clock.ElapsedMilliseconds >= sliceMilliseconds;
            fine.sliceExpired = Expired;
            foreach (var item in decoded)
                fine.textures[item.Key] = item.Value;
            var definitions = new Dictionary<string, ModelDefinition>(
                StringComparer.OrdinalIgnoreCase
            );
            var hidden = new HashSet<MeshData>(ReferenceEqualityComparer.Instance);
            var materials = new HashSet<StudioMaterial>(ReferenceEqualityComparer.Instance);
            long bytes = 0;
            int faces = 0;
            foreach (var (p, _) in candidates)
            {
                ct.ThrowIfCancellationRequested();
                if ((!source.FullGeometry && faces >= 2400000) || bytes >= 1280L << 20)
                    break;
                if (unavailable.Contains(p))
                    continue;
                bool present = resident.TryGetValue(p, out var previous);
                var pieces = previous;
                if (!present || partials.Contains(p))
                {
                    // Continue drawing existing residents while later additions wait for a slice.
                    if (Expired())
                    {
                        Pending = true;
                        if (!present)
                            continue;
                        unfinished.Add(p);
                    }
                    else
                        try
                        {
                            if (!definitions.TryGetValue(p.File.Path, out var definition))
                                definitions[p.File.Path] = definition = p.File.GetModelDefinition();
                            int start = fine.Parts.Count;
                            fine.movement = p.Motion;
                            fine.currentVisibility = p.SkyVisibility;
                            fine.currentBehaviour = p.Behaviour;
                            fine.waitingForMaps = false;
                            fine.fallbackParts = p.Original;
                            long before = clock.ElapsedMilliseconds;
                            if (source.FullGeometry && p.Original.Length > 0)
                            {
                                // A texture promotion must not duplicate full-resolution vertex buffers.
                                var meshes = definition
                                    .GetModel(definition.AvailableQualities.First())
                                    .Meshes;
                                foreach (var original in p.Original)
                                {
                                    var mesh = meshes.FirstOrDefault(m =>
                                        m.Index == original.MeshIndex
                                    );
                                    var map =
                                        mesh == null ? null : fine.Material(mesh, null, false, ct);
                                    fine.Parts.Add(
                                        map == null || map == original.Surface
                                            ? original
                                            : original with
                                            {
                                                Surface = map,
                                            }
                                    );
                                }
                            }
                            else
                                fine.Add(definition, p.Transform, ct);
                            if (clock.ElapsedMilliseconds - before > 65)
                                Trace?.Invoke(
                                    $"{p.File.Path} {fine.Parts.Count - start} meshes {clock.ElapsedMilliseconds - before} ms"
                                );
                            pieces = fine.Parts.GetRange(start, fine.Parts.Count - start).ToArray();
                            if (
                                pieces.Length == 0
                                || pieces.Any(x => x.Surface == null)
                                    && p.Original.Length > 0
                                    && p.Original.All(x => x.Surface != null)
                            )
                            {
                                unavailable.Add(p);
                                continue;
                            }
                            if (fine.waitingForMaps)
                            {
                                Pending = true;
                                unfinished.Add(p);
                            }
                            // Unchanged meshes keep their GPU buffers when the next map arrives.
                            if (previous?.Length == pieces.Length)
                                for (int i = 0; i < pieces.Length; i++)
                                    if (
                                        ReferenceEquals(previous[i].Surface, pieces[i].Surface)
                                        && previous[i].MeshIndex == pieces[i].MeshIndex
                                    )
                                        pieces[i] = previous[i];
                            changed = true;
                        }
                        catch (Exception e)
                            when (e is not (OperationCanceledException or OutOfMemoryException))
                        {
                            unavailable.Add(p);
                            continue;
                        }
                }
                if (pieces == null)
                    continue;
                foreach (var mesh in pieces)
                {
                    faces += mesh.Indices.Length / 3;
                    if (mesh.Surface is { } s && materials.Add(s))
                        bytes += s.TextureBytes;
                }
                next.Add(p, pieces);
                hidden.UnionWith(p.Original);
            }
            decoded.Clear();
            foreach (var pair in fine.textures)
                if (pair.Value != null && materials.Contains(pair.Value))
                    decoded[pair.Key] = pair.Value;
            resident = next;
            partials = unfinished;
            UpdateCollision(eye, ct, sliceMilliseconds > 0);
            UpdateGrass(eye, ct, Pending, sliceMilliseconds > 0);
            return source
                .Parts.Where(p => !hidden.Contains(p))
                .Concat(next.Values.SelectMany(m => m))
                .Concat(patches.Values.SelectMany(m => m))
                .Concat(collision.Values.SelectMany(m => m))
                .ToArray();
        }
    }
}
