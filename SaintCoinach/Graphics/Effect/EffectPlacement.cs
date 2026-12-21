#nullable enable
using System;
using System.Collections.Generic;
using System.Numerics;
using SaintCoinach.Inspection;
using Block = SaintCoinach.Inspection.AvfxBlock;

namespace SaintCoinach.Graphics.Effect;

using SaintCoinach.Graphics.Preview;
using SaintCoinach.Graphics.Scene;
using Vector3 = System.Numerics.Vector3;
using Vector4 = System.Numerics.Vector4;

public readonly record struct EffectPoint(int Origin, int Type, int Id);

public sealed record EffectPlacement(
    Vector3 Scale,
    Vector3 Rotation,
    Vector3 Position,
    Vector4 Color,
    EffectPoint Start,
    EffectPoint Goal
);

// Read by the renderer while the playback thread may already be sampling the next frame.
public sealed class EffectPose
{
    #region Fields

    readonly IReadOnlyDictionary<string, int> indices;
    readonly Matrix4x4[] pose;
    readonly float height,
        targetDistance;

    #endregion
    #region Properties

    internal Matrix4x4? WeaponRoot { get; init; }
    internal Matrix4x4 SceneRoot { get; init; } = Matrix4x4.Identity;

    #endregion
    readonly EffectPose? target;

    public static EffectPose Target(IO.PackCollection packs, string skeleton, Scene scene)
    {
        var bones = new Dictionary<string, Matrix4x4>();
        try
        {
            if (packs.FileExists(skeleton))
                bones = Motion.BindTransforms(packs, skeleton);
        }
        catch (Exception e) when (e is not (OutOfMemoryException or OperationCanceledException)) { }
        var names = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var transforms = new List<Matrix4x4>();
        foreach (var pair in bones)
        {
            names[pair.Key] = transforms.Count;
            transforms.Add(pair.Value);
        }
        return new EffectPose(names, transforms.ToArray(), scene.BodyScale, 0)
        {
            Center = scene.Center.Y,
        };
    }

    internal float Center { get; init; }

    internal EffectPose(
        IReadOnlyDictionary<string, int> indices,
        Matrix4x4[] world,
        float height,
        float targetDistance,
        EffectPose? target = null
    )
    {
        this.target = target;
        this.indices = indices;
        pose = (Matrix4x4[])world.Clone();
        this.height = height;
        this.targetDistance = targetDistance;
    }

    internal Matrix4x4 Resolve(EffectPoint point, string? name, int id, bool orient, int mode) =>
        ResolveLocal(point, name, id, orient, mode) * SceneRoot;

    private Matrix4x4 ResolveLocal(EffectPoint point, string? name, int id, bool orient, int mode)
    {
        if (WeaponRoot is { } root)
            return root;
        if (point.Origin == 2 && targetDistance > 0)
        {
            var at = Matrix4x4.CreateTranslation(0, 0, targetDistance);
            if (target == null)
                return Matrix4x4.CreateTranslation(
                    0,
                    mode == 2 || mode == 3 && id > 0 && id != 29 ? 1 : 0,
                    targetDistance
                );
            if (mode is 0 or 1)
                return at;
            return target.Resolve(point, mode == 2 ? "j_sebo_c" : name, id, orient, mode)
                * Matrix4x4.CreateRotationY(MathF.PI)
                * at;
        }
        if (point.Origin == 255)
            return Matrix4x4.Identity;
        bool weapon = point.Type is 1 or 2;
        if (string.IsNullOrEmpty(name) || !indices.ContainsKey(name))
            name = weapon
                ? (point.Type == 2 ? "n_hte_l" : "n_hte_r")
                : id switch
                {
                    1 or 25 or 26 or 27 or 43 or 44 => "j_kao",
                    3 or 4 or 5 => "n_hte_r",
                    6 => "j_ude_a_r",
                    7 => "j_ude_a_l",
                    8 => "j_ude_b_r",
                    9 => "j_ude_b_l",
                    10 => "j_asi_b_r",
                    11 => "j_asi_b_l",
                    28 => "j_sebo_c",
                    29 => "n_root",
                    30 => "n_hara",
                    31 => "j_kosi",
                    32 => "j_te_r",
                    33 => "j_te_l",
                    34 => "j_asi_d_r",
                    35 => "j_asi_d_l",
                    _ => "",
                };
        if (!indices.TryGetValue(name, out int index))
        {
            if (point.Origin != 2 || id == 29)
                return Matrix4x4.Identity;
            if (
                !indices.TryGetValue("j_sebo_c", out index)
                && !indices.TryGetValue("n_hara", out index)
            )
                return Matrix4x4.CreateTranslation(0, Center, 0);
        }
        var matrix = pose[index];
        var anchor = Matrix4x4.CreateTranslation(matrix.Translation * height);
        return (orient || weapon) && Matrix4x4.Decompose(matrix, out _, out var rotation, out _)
            ? Matrix4x4.CreateFromQuaternion(rotation) * anchor
            : anchor;
    }
}

public sealed partial class Effect
{
    static EffectPoint Reference(Block? point, EffectPlacement? placement, bool goal = false)
    {
        bool target = point?.Int(AvfxTag.BindPointType, goal ? 1 : 0) == 1;
        var reference = (target ? placement?.Goal : placement?.Start) ?? default;
        return target && reference.Origin == 0
            ? new EffectPoint(2, reference.Type, reference.Id)
            : reference;
    }

    // Only target emitters count. A projectile references the target at launch
    // via PrpG, but does not apply damage there until the impact event.
    public bool StartsOnTarget(EffectPlacement? placement) => FirstTargetFrame(placement) != null;

    // Birth is in 60 Hz AVFX ticks, including nested emitter delays. Return
    // the first visible target tick, not the time the cast opened its AVFX.
    internal int? FirstTargetFrame(EffectPlacement? placement)
    {
        float first = float.PositiveInfinity;
        foreach (var sprite in sprites)
        {
            if (sprite.Born >= first || sprite.Born + sprite.Life + sprite.Hold <= 0)
                continue;
            if (Reference(sprite.Binder?.Get(AvfxTag.PropStart), placement).Origin == 2)
                first = Math.Max(0, sprite.Born);
        }
        return float.IsFinite(first) ? (int)MathF.Ceiling(first * .5f) : null;
    }

    // A flight curve belongs to the bound timeline. Hundreds of trail particles can
    // share that clock. Only infer an arrival when the binder actually reaches its goal.
    internal int? ProjectileArrival(EffectPlacement? placement)
    {
        var visited = new HashSet<(Block Binder, float Start)>();
        float earliest = float.PositiveInfinity;
        foreach (var sprite in sprites)
        {
            if (
                sprite.Binder is not { } binder
                || binder.Int(AvfxTag.BinderVariant) is not (1 or 2 or 4)
                || binder.Get(AvfxTag.PropGoal) is not { } goal
                || Reference(goal, placement, true).Origin != 2
                || Reference(binder.Get(AvfxTag.PropStart), placement).Origin == 2
                || !visited.Add((binder, sprite.BaseTime))
            )
                continue;
            var keys = binder
                .Get(AvfxTag.Data)
                ?.Get(AvfxTag.CarryOverFactor)
                ?.Get(AvfxTag.Keys)
                ?.Keys();
            int life = binder.Int(AvfxTag.Life);
            if (keys == null || keys.Count == 0)
            {
                if (life > 0)
                    earliest = Math.Min(earliest, sprite.BaseTime + life);
                continue;
            }
            int end = Math.Min(3600, life > 0 ? life : keys[^1].Time);
            if (FlightProgress(binder, 0, sprite.Life) >= 1)
                continue;
            for (int tick = 1; tick <= end && tick + sprite.BaseTime < earliest; tick++)
                if (FlightProgress(binder, tick, sprite.Life) >= .9999f)
                {
                    earliest = tick + sprite.BaseTime;
                    break;
                }
        }
        return float.IsFinite(earliest) ? (int)MathF.Ceiling(Math.Max(0, earliest) * .5f) : null;
    }

    static float FlightProgress(Block binder, float age, float fallbackLife)
    {
        int life = binder.Int(AvfxTag.Life);
        float linear = Math.Clamp(age / (life > 0 ? life : fallbackLife), 0, 1);
        return Math.Clamp(
            binder.Get(AvfxTag.Data)?.Value(AvfxTag.CarryOverFactor, age, linear) ?? linear,
            -4,
            4
        );
    }

    public bool UsesTarget(EffectPlacement? placement) =>
        sprites.Exists(sprite =>
            Reference(sprite.Binder?.Get(AvfxTag.PropStart), placement).Origin == 2
            || (
                sprite.Binder?.Int(AvfxTag.BinderVariant) is 1 or 2 or 4
                && Reference(sprite.Binder.Get(AvfxTag.PropGoal), placement, true).Origin == 2
            )
        );

    static Matrix4x4 Attachment(
        Sprite s,
        float age,
        Matrix4x4 camera,
        EffectPlacement? placement,
        EffectPose? actor
    )
    {
        var binder = s.Binder;
        var start = binder?.Get(AvfxTag.PropStart);
        Matrix4x4 Point(Block? point, EffectPoint reference)
        {
            int mode = point?.Int(AvfxTag.BindTargetPointType, 3) ?? 3;
            int id = mode == 3 ? point?.Int(AvfxTag.BindPointId, reference.Id) ?? reference.Id : 0;
            var name = mode == 3 ? point?.Get(AvfxTag.Name)?.Path.Split('\0')[0] : null;
            var pose =
                actor?.Resolve(
                    reference,
                    name,
                    id,
                    binder?.Int(AvfxTag.FollowingTargetOrientation) != 0,
                    mode
                )
                ?? Matrix4x4.Identity;
            var offset = point?.XYZ(AvfxTag.Position, age) ?? Vector3.Zero;
            return Matrix4x4.CreateTranslation(offset) * pose;
        }
        var matrix = Point(start, Reference(start, placement));
        if (binder != null)
        {
            if (
                binder.Int(AvfxTag.BinderVariant) is 1 or 2 or 4
                && binder.Get(AvfxTag.PropGoal) is { } goal
            )
            {
                var end = Point(goal, Reference(goal, placement, true)).Translation;
                // COF can start negative for a wind-up, and often reaches one
                // well before Life expires. Do not stretch it to the binder lifetime.
                float u = FlightProgress(binder, age, s.Life);
                if (
                    binder.Int(AvfxTag.BinderVariant) == 2
                    && binder.Get(AvfxTag.Prop1) is { } block
                    && binder.Get(AvfxTag.Prop2) is { } b
                )
                {
                    var p1 = Point(block, Reference(block, placement)).Translation;
                    var p2 = Point(b, Reference(b, placement)).Translation;
                    float v = 1 - u;
                    matrix.Translation =
                        v * v * v * matrix.Translation
                        + 3 * v * v * u * p1
                        + 3 * v * u * u * p2
                        + u * u * u * end;
                }
                else
                    matrix.Translation = Vector3.Lerp(matrix.Translation, end, u);
            }
            int mode = binder.Int(AvfxTag.BinderRotationType);
            if (mode is 1 or 2 or 3 or 4)
                matrix =
                    Facing(camera, mode is 2 or 4, Vector3.UnitY)
                    * Matrix4x4.CreateTranslation(matrix.Translation);
        }
        return placement == null
            ? matrix
            : Compose(placement.Scale, Rotation(placement.Rotation, 0), placement.Position, 0)
                * matrix;
    }

    static Matrix4x4 Facing(Matrix4x4 camera, bool lockAxis, Vector3 up)
    {
        var inverse = Matrix4x4.Transpose(camera);
        if (!lockAxis || up.LengthSquared() < 1e-10f)
            return inverse;
        up = Vector3.Normalize(up);
        var right = Vector3.Cross(up, Vector3.TransformNormal(Vector3.UnitZ, inverse));
        if (right.LengthSquared() < 1e-9f)
            right = Vector3.Cross(up, Vector3.TransformNormal(Vector3.UnitY, inverse));
        right = Vector3.Normalize(right);
        var front = Vector3.Cross(right, up);
        return new(
            right.X,
            right.Y,
            right.Z,
            0,
            up.X,
            up.Y,
            up.Z,
            0,
            front.X,
            front.Y,
            front.Z,
            0,
            0,
            0,
            0,
            1
        );
    }
}
