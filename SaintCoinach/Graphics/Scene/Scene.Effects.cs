#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Threading;

namespace SaintCoinach.Graphics.Scene;

using SaintCoinach.Graphics.Effect;
using Vector3 = System.Numerics.Vector3;

public sealed record SceneLamp(
    Vector3 Position,
    float Range,
    Vector3 Radiance,
    int Kind,
    Inspection.ZoneEntry? Bounds = null
);

public sealed record WorldEffect(
    Effect Asset,
    EffectPlacement Placement,
    Matrix4x4 World,
    SceneTransform? Motion,
    Inspection.ObjectBehaviour? Behaviour = null
)
{
    public EffectPose Pose(float time) =>
        new EffectPose(new Dictionary<string, int>(), [], 1, 0)
        {
            WeaponRoot = Motion == null ? World : World * Motion.Delta(time),
        };
}

public sealed partial class Scene
{
    static ScenePoint LightPoint(
        string layer,
        uint id,
        string name,
        Vector3 position,
        Inspection.LayerEmission e,
        Inspection.ZoneEntry? bounds,
        SceneTransform? motion = null
    ) =>
        new(layer, "Light", id, name, position)
        {
            Motion = motion,
            Lamp = new(
                position,
                e.Range,
                new Vector3(e.Color.X, e.Color.Y, e.Color.Z) * e.Intensity,
                e.Kind,
                bounds
            ),
        };

    static ScenePoint EffectPointAt(
        string layer,
        uint id,
        string name,
        Matrix4x4 world,
        string path,
        Inspection.LayerEmission e,
        SceneTransform? motion
    ) =>
        new(layer, "VFX", id, name, world.Translation, path)
        {
            World = world,
            AutoPlay = e.AutoPlay,
            Color = e.Color,
            Motion = motion,
        };

    public sealed class LocalEffects(Scene source)
    {
        readonly Dictionary<string, Effect?> cache = new(StringComparer.OrdinalIgnoreCase);

        public WorldEffect[] Near(Vector3 eye, CancellationToken token)
        {
            if (source.worldPacks is not { } packs)
                return [];
            List<WorldEffect> result = [];
            var closest = source
                .points.Where(p =>
                    p.AutoPlay
                    && p.Path?.EndsWith(".avfx", StringComparison.OrdinalIgnoreCase) == true
                )
                .Select(p => (point: p, d: Vector3.DistanceSquared(p.Position, eye)))
                // On effects-only stages the surrounding space and floor are themselves AVFX.
                // The camera can be far outside the ordinary local effect radius.
                .Where(x => source.Parts.Count == 0 || x.d <= 55 * 55)
                .OrderBy(x => x.d)
                .Take(24)
                .ToArray();
            foreach (
                var path in cache.Keys.Where(k => !closest.Any(x => x.point.Path == k)).ToArray()
            )
                cache.Remove(path);
            foreach (var (p, _) in closest)
            {
                token.ThrowIfCancellationRequested();
                var path = p.Path!;
                if (!cache.TryGetValue(path, out var asset))
                {
                    try
                    {
                        if (
                            packs.TryGetFile(path, out var file)
                            && file.CommonHeader.Length <= 8 << 20
                        )
                            asset = new Effect(packs, file.GetData(), token);
                    }
                    catch (Exception e)
                        when (e is not (OperationCanceledException or OutOfMemoryException))
                    {
                        System.Diagnostics.Debug.WriteLine(path + " " + e.Message);
                    }
                    cache[path] = asset;
                }
                if (asset is { Duration: > 0 })
                    result.Add(
                        new(
                            asset,
                            new(Vector3.One, default, default, p.Color, default, default),
                            p.World,
                            p.Motion,
                            p.Behaviour
                        )
                    );
            }
            return result.ToArray();
        }
    }
}
