#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;

namespace SaintCoinach.Inspection;

// SCN1 motion handlers and timeline binding conventions from ironworks and XIViewer.
public sealed class SceneMovement
{
    #region Fields

    readonly Dictionary<uint, Func<float, Matrix4x4, Matrix4x4>> drivers = [];

    #endregion
    #region Properties

    public IReadOnlyList<SceneDoor> Doors { get; private set; } = [];
    public IEnumerable<uint> Instances => drivers.Keys;

    #endregion

    public bool Has(uint id) => drivers.ContainsKey(id);

    public Matrix4x4 Sample(uint id, float seconds, Matrix4x4 placement) =>
        drivers.TryGetValue(id, out var driver) ? driver(seconds * 30, placement) : placement;

    static Matrix4x4 Rotate(Vector3 r) =>
        Matrix4x4.CreateRotationX(r.X)
        * Matrix4x4.CreateRotationY(r.Y)
        * Matrix4x4.CreateRotationZ(r.Z);

    public static SceneMovement Read(ReadOnlyMemory<byte> data)
    {
        var result = new SceneMovement();
        var reader = new AssetBuffer(data);
        int body = reader.LayerSection().Body;
        if (reader.ReadInt32(body + 16) > 0)
        {
            try
            {
                foreach (var timeline in SceneTimeline.Read(data).Where(t => t.AutoPlay))
                    result.Bind(timeline);
            }
            catch (InvalidDataException)
            { /* Independent handlers can still be used. */
            }
        }
        var handlers = SceneHandlers.Read(data);
        result.Doors = handlers.Doors;
        foreach (var spin in handlers.Spins)
        {
            float period = spin.Period;
            if (period == 0 || !float.IsFinite(period))
                continue;
            var axis = spin.Axis switch
            {
                0 => Vector3.UnitX,
                2 => Vector3.UnitZ,
                _ => Vector3.UnitY,
            };
            result.drivers.TryAdd(
                spin.Instance,
                (time, pose) =>
                    Compose(
                        pose,
                        Vector3.Zero,
                        Matrix4x4.CreateFromAxisAngle(axis, (time / period % 1) * MathF.Tau),
                        Vector3.One
                    )
            );
        }
        foreach (var animation in handlers.Animations)
        foreach (uint id in animation.Instances)
            result.drivers.TryAdd(
                id,
                (time, pose) =>
                    Compose(
                        pose,
                        animation.Translation.At(time),
                        Rotate(animation.Rotation.At(time)),
                        animation.Scale.At(time, true)
                    )
            );
        return result;
    }

    static Matrix4x4 Compose(Matrix4x4 pose, Vector3 offset, Matrix4x4 rotation, Vector3 scale)
    {
        if (!Matrix4x4.Decompose(pose, out var size, out var facing, out var position))
            return pose;
        return Matrix4x4.CreateScale(size * scale)
            * rotation
            * Matrix4x4.CreateFromQuaternion(facing)
            * Matrix4x4.CreateTranslation(position + offset);
    }

    void Bind(SceneTimeline timeline)
    {
        var items = timeline.Timeline.Items;
        int duration = Math.Max(1, items.FirstOrDefault(item => item.Tag == "TMDH")?.Duration ?? 1);
        foreach (var (key, instance) in timeline.Bindings)
        {
            // Scene bindings address the actor's time field. A single actor can drive several tracks.
            var actor = items.FirstOrDefault(item => item.Tag == "TMAC" && item.Time == key);
            if (actor == null)
                continue;
            var transform = new TimelineTransform();
            List<(int At, Matrix4x4 Pose)> steps = [];
            foreach (var track in actor.References)
            foreach (
                var id in items
                    .FirstOrDefault(item =>
                        item.Tag == "TMTR" && item.Id == track && item.ConditionOffset == 0
                    )
                    ?.References
                    ?? []
            )
            {
                var command = items.FirstOrDefault(item => item.IsCommand && item.Id == id);
                if (command?.Instruction is not { } action)
                    continue;
                if (
                    action is TimelineCommand.TransformCurve { CurveId: int curveId }
                    && items.FirstOrDefault(item => item.Tag == "TMFC" && item.Id == curveId)
                        is { } rig
                )
                    transform.Bind(rig.Curves);
                if (action is TimelineCommand.Transform { Translation: { } pos, Rotation: { } r })
                    steps.Add((command.Time ?? 0, Rotate(r) * Matrix4x4.CreateTranslation(pos)));
            }
            if (!transform.HasChannels && steps.Count == 0)
                continue;
            var ordered = steps.OrderBy(s => s.At).ToArray();
            drivers.TryAdd(
                (uint)instance,
                (tick, pose) =>
                {
                    float t = timeline.Loop ? tick % duration : Math.Min(tick, duration);
                    if (!transform.HasChannels)
                    {
                        for (int i = ordered.Length - 1; i >= 0; i--)
                            if (
                                ordered[i].At <= t
                                && Matrix4x4.Decompose(pose, out var size, out _, out _)
                            )
                                return Matrix4x4.CreateScale(size) * ordered[i].Pose;
                        return pose;
                    }
                    return transform.Sample(t);
                }
            );
        }
    }
}
