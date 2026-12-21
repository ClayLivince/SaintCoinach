#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Threading;
using SaintCoinach.Imaging;
using SaintCoinach.Inspection;
using Block = SaintCoinach.Inspection.AvfxBlock;
using SC = SaintCoinach.IO;

namespace SaintCoinach.Graphics.Effect;

using SaintCoinach.Graphics.Preview;
using Vector3 = System.Numerics.Vector3;
using Vector4 = System.Numerics.Vector4;

// Deterministic emission schedule for playback and seeking.
public sealed partial class Effect
{
    #region Fields

    private const int MaxSprites = 4096;
    readonly List<Sprite> sprites = [];
    readonly List<(Block Data, AvfxEffectorKind Type, float Start, float End)> filters = [];

    #endregion

    sealed record Ancestor(Block Emitter, float Start, Ancestor? Parent)
    {
        public Matrix4x4 At(float now) =>
            Transform(Emitter, now - Start) * (Parent?.At(now) ?? Matrix4x4.Identity);
    }

    record Sprite(
        Block Emitter,
        Block Particle,
        Block Link,
        Pixels Texture,
        float Start,
        float Born,
        float Life,
        Vector3 Origin,
        Vector3 Velocity,
        Vector3 Spin,
        Mesh? Geometry,
        Ancestor? Parent,
        Block? Binder,
        float BaseTime,
        Pixels? Distortion,
        bool Screen,
        Pixels? Second,
        AvfxTag PrimarySlot,
        Pixels? Third,
        Pixels? Fourth,
        Pixels? Palette,
        Pixels? Reflection,
        Pixels? Normal,
        float Hold,
        Vector3[]? Injection
    );

    #region Properties

    public Matrix4x4 Revision { get; } = Matrix4x4.Identity;
    public Vector4 RevisionColor { get; } = Vector4.One;

    public byte[]? CopyShader { get; }
    public bool ReferenceGrid => weatherParticles == null && sprites.All(sprite => sprite.Screen);
    public bool HasFilters => filters.Count > 0;

    public bool PreviewUnscheduled { get; private set; }
    public float Duration { get; }
    public string Summary { get; }

    #endregion

    public Effect(
        SC.PackCollection packs,
        byte[] bytes,
        CancellationToken ct,
        int sustainFrames = 0
    )
    {
        var file = AvfxFile.Read(bytes);
        Revision = Compose(
            file.RevisedScale ?? Vector3.One,
            Rotation(file.RevisedRotation ?? Vector3.Zero, 0),
            file.RevisedPosition ?? Vector3.Zero,
            0
        );
        RevisionColor = new(file.RevisedColor ?? Vector3.One, 1);
        var schedule = new EmissionScheduler(this, packs, file, ct, sustainFrames);
        schedule.Build();
        if (sprites.Count == 0 && !HasFilters)
            throw new NotSupportedException(
                "No playable textured particles. See the structure for models, nested emitters or missing textures."
            );
        if (HasFilters || sprites.Any(sprite => sprite.Screen))
            CopyShader = SaintCoinach.Graphics.ShPk.Dx11ShaderPack.CopyPixelShader(packs);
        Duration =
            Math.Clamp(
                sprites
                    .Select(sprite => sprite.Born + sprite.Life + sprite.Hold)
                    .Concat(filters.Select(s => s.End))
                    .Max(),
                1,
                3600
            ) / 60;
        SelectNativeColorPrograms(packs);
        InitializeBounds();
        Summary =
            (PreviewUnscheduled ? "Unscheduled preview · " : "")
            + (ReferenceGrid ? "Reference grid · " : "")
            + $"3D · {schedule.ResolvedMeshCount} meshes · {sprites.Count} particles · {schedule.ResolvedTextureCount} textures · {schedule.MissingCount} unresolved"
            + (schedule.IsLimited ? " · limited" : "");
    }

    private static AvfxBlendMode BlendFor(int mode) =>
        mode switch
        {
            >= 0 and <= 8 => (AvfxBlendMode)mode,
            >= 9 and <= 12 => (AvfxBlendMode)(mode - 8),
            _ => AvfxBlendMode.Alpha,
        };

    private void SelectNativeColorPrograms(SC.PackCollection packs)
    {
        foreach (var sprite in sprites.DistinctBy(sprite => sprite.Particle))
        {
            var particle = sprite.Particle;
            if (
                sprite.Screen
                || sprite.PrimarySlot != AvfxTag.ColorTexture1
                || particle.Int(AvfxTag.UvSetCount) is < 1 or > 4
                || particle.Int(AvfxTag.DepthOffsetType) != 0
                || particle.Int(AvfxTag.DrawModeType)
                    is not (0 or 1 or 2 or 3 or 4 or 8 or 9 or 10 or 11 or 12)
                || particle.Get(AvfxTag.ColorTexture1)?.Int(AvfxTag.Enabled) != 1
            )
                continue;
            var name = sprite.Geometry == null ? "apricot_shape.shpk" : "apricot_model.shpk";
            if (
                ShPk
                    .Dx11ShaderPack.Open(packs, name)
                    ?.ParticleColor(BlendFor(particle.Int(AvfxTag.DrawModeType)), particle) is
                { } stage
            )
                colorPrograms[particle] = stage;
        }
    }

    public static (Effect Fx, TimelineClip Event)[] LoadTimeline(
        SC.PackCollection packs,
        IEnumerable<TimelineClip> selectedFx,
        CancellationToken token,
        Action<string>? log = null
    )
    {
        var result = new List<(Effect Fx, TimelineClip Event)>();
        var cache = new Dictionary<(string, int), Effect>();
        foreach (var fx in selectedFx.OrderBy(clip => clip.Frame))
        {
            token.ThrowIfCancellationRequested();
            try
            {
                var key = (fx.Path, Math.Max(0, fx.CastFrames - fx.Frame) * 2);
                if (!cache.TryGetValue(key, out var asset))
                {
                    var file = packs.GetFile(fx.Path);
                    if (file.CommonHeader.Length > 48 << 20)
                        continue;
                    cache[key] = asset = new Effect(packs, file.GetData(), token, key.Item2)
                    {
                        SourcePath = fx.Path,
                    };
                }
                result.Add((asset, fx));
            }
            catch (Exception ex)
                when (ex is not (OperationCanceledException or OutOfMemoryException))
            {
                log?.Invoke(fx.Path + " " + ex.Message);
            }
        }
        return result.ToArray();
    }
}
