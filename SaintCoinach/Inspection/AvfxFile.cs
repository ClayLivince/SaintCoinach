#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Text;
using Block = SaintCoinach.Inspection.AvfxBlock;

namespace SaintCoinach.Inspection;

public enum AvfxDrawLayer
{
    Screen,
    BaseUpper,
    Base,
    BaseLower,
    InWater,
    BeforeCloud,
    BehindCloud,
    BeforeSky,
    PostUi,
    PrevUi,
    FitWater,
}

public enum AvfxDrawOrder
{
    Default,
    Reverse,
    Depth,
}

public enum AvfxDirectionalLight
{
    None,
    InLocal,
    InGame,
}

public enum AvfxPointLight
{
    None,
    CreateTimeBackground,
    AlwaysBackground,
    LocalVfx,
    GlobalVfx,
}

public enum AvfxClipKind
{
    Unknown,
    Kill,
    Reset,
    End,
    FadeIn,
    UnlockLoopPoint,
    Trigger,
    RandomTrigger,
}

public enum AvfxInterpolation : short
{
    Spline,
    Linear,
    Step,
}

public enum AvfxBehaviour
{
    None = -1,
    Constant,
    Repeat,
    Add,
}

public enum AvfxRandomKind
{
    FirstPlusMinus,
    FirstPlus,
    FirstMinus,
    AlwaysPlusMinus,
    AlwaysPlus,
    AlwaysMinus,
}

public readonly record struct AvfxFade(bool Enabled, float Inner, float Outer);

public readonly record struct AvfxScheduleEntry(bool Enabled, int TimelineIndex, int StartFrame);

public readonly record struct AvfxEmitterEntry(
    bool Enabled,
    int EmitterIndex,
    int BinderIndex,
    int StartFrame,
    int EndFrame
);

public sealed record AvfxTimeline(int BinderIndex, IReadOnlyList<AvfxEmitterEntry> Entries);

public sealed class AvfxFile
{
    private AvfxFile(uint version, Block root)
    {
        Version = version;
        Root = root;
        Models = root.All(AvfxTag.Model).Select(model => new AvfxModel(model)).ToArray();
        Textures = root.All(AvfxTag.Texture).Select(block => block.Path).ToArray();
        Schedule = Schedulers
            .SelectMany(scheduler => scheduler.TimelineItems)
            .Select(entry => new AvfxScheduleEntry(
                entry.Int(AvfxTag.Enabled, 1) != 0,
                entry.Int(AvfxTag.TimelineIndex, -1),
                entry.Int(AvfxTag.StartTime)
            ))
            .ToArray();
        Tracks = Timelines
            .Select(timeline => new AvfxTimeline(
                timeline.Int(AvfxTag.TimelineBinderIndex, -1),
                timeline
                    .TimelineItems.Select(item => new AvfxEmitterEntry(
                        item.Int(AvfxTag.Enabled, 1) != 0,
                        item.Int(AvfxTag.EmitterIndex, -1),
                        item.Int(AvfxTag.ItemBinderIndex, -1),
                        item.Int(AvfxTag.StartTime),
                        item.Int(AvfxTag.EndTime)
                    ))
                    .ToArray()
            ))
            .ToArray();
    }

    public static AvfxFile Read(byte[] bytes)
    {
        if (
            bytes.Length < 8
            || !bytes.AsSpan().StartsWith("XFVA"u8)
            || BitConverter.ToInt32(bytes, 4) != bytes.Length - 8
        )
            throw new InvalidDataException("Invalid AVFX header");
        var root = new AvfxBlock(AvfxTag.Root, bytes, 8, bytes.Length);
        int budget = 500000;
        root.Parse(0, ref budget);
        if (root.Get(AvfxTag.Version) is not { } version || version.Bytes.Length != 4)
            throw new InvalidDataException("Missing AVFX version");
        return new(unchecked((uint)version.Signed!.Value), root);
    }

    // A missing channel uses its neutral value. An absent vector remains absent.
    private Vector3? RevisionVector(AvfxTag x, AvfxTag y, AvfxTag z, float neutral) =>
        Root.Get(x) == null && Root.Get(y) == null && Root.Get(z) == null
            ? null
            : new Vector3(
                Root.Scalar(x, neutral),
                Root.Scalar(y, neutral),
                Root.Scalar(z, neutral)
            );

    Vector3? Vector(AvfxTag x, AvfxTag y, AvfxTag z) =>
        Root.Get(x)?.Float is float a
        && Root.Get(y)?.Float is float b
        && Root.Get(z)?.Float is float c
            ? new(a, b, c)
            : null;

    Vector2? Range(AvfxTag x, AvfxTag y) =>
        Root.Get(x)?.Float is float a && Root.Get(y)?.Float is float b ? new(a, b) : null;

    AvfxFade? Fade(AvfxTag name) =>
        Root.Get(name.WithSuffix(AvfxTag.EnableSuffix))?.Flag is bool enabled
        && Range(name.WithSuffix(AvfxTag.InSuffix), name.WithSuffix(AvfxTag.OutSuffix)) is { } range
            ? new(enabled, range.X, range.Y)
            : null;

    #region Properties

    public uint Version { get; }
    public AvfxBlock Root { get; }
    public IReadOnlyList<AvfxScheduleEntry> Schedule { get; }
    public IReadOnlyList<AvfxTimeline> Tracks { get; }
    public bool? DelayFastParticle => Root.Get(AvfxTag.IsDelayFastParticle)?.Flag;
    public bool? FitGround => Root.Get(AvfxTag.IsFitGround)?.Flag;
    public bool? TransformSkip => Root.Get(AvfxTag.SkipTransform)?.Flag;
    public bool? AllStopOnHide => Root.Get(AvfxTag.IsAllStopOnHide)?.Flag;
    public bool? CanBeClippedOut => Root.Get(AvfxTag.CanBeClippedOut)?.Flag;
    public bool? CameraSpace => Root.Get(AvfxTag.IsCameraSpace)?.Flag;
    public bool? FullEnvironmentLight => Root.Get(AvfxTag.IsFullEnvLight)?.Flag;
    public bool? ClipBoxEnabled => Root.Get(AvfxTag.ClipBoxEnabled)?.Flag;
    public bool? OwnClipSettings => Root.Get(AvfxTag.IsClipOwnSetting)?.Flag;
    public bool? GlobalFogEnabled => Root.Get(AvfxTag.GlobalFogEnabled)?.Flag;
    public float? BiasZMaxScale => Root.Get(AvfxTag.BiasZmaxScale)?.Float;
    public float? BiasZMaxDistance => Root.Get(AvfxTag.BiasZmaxDistance)?.Float;
    public float? SoftParticleFadeRange => Root.Get(AvfxTag.SoftParticleFadeRange)?.Float;
    public float? SortKeyOffset => Root.Get(AvfxTag.SoftKeyOffset)?.Float;
    public float? GlobalFogInfluence => Root.Get(AvfxTag.GlobalFogInfluence)?.Float;
    public Vector3? ClipBox => Vector(AvfxTag.ClipBoxX, AvfxTag.ClipBoxY, AvfxTag.ClipBoxZ);
    public Vector3? ClipBoxSize =>
        Vector(AvfxTag.ClipBoxSizeX, AvfxTag.ClipBoxSizeY, AvfxTag.ClipBoxSizeZ);
    public Vector2? NearClip => Range(AvfxTag.NearClipBegin, AvfxTag.NearClipEnd);
    public Vector2? FarClip => Range(AvfxTag.FarClipBegin, AvfxTag.FarClipEnd);
    public AvfxDrawLayer? DrawLayer => (AvfxDrawLayer?)Root.Get(AvfxTag.DrawLayerType)?.Signed;
    public AvfxDrawOrder? DrawOrder => (AvfxDrawOrder?)Root.Get(AvfxTag.DrawOrderType)?.Signed;
    public AvfxDirectionalLight? DirectionalLight =>
        (AvfxDirectionalLight?)Root.Get(AvfxTag.DirectionalLightSourceType)?.Signed;
    public AvfxPointLight? PointLight1 =>
        (AvfxPointLight?)Root.Get(AvfxTag.PointLightsType1)?.Signed;
    public AvfxPointLight? PointLight2 =>
        (AvfxPointLight?)Root.Get(AvfxTag.PointLightsType2)?.Signed;
    public Vector3? RevisedPosition =>
        RevisionVector(
            AvfxTag.RevisedValuesPosX,
            AvfxTag.RevisedValuesPosY,
            AvfxTag.RevisedValuesPosZ,
            0
        );
    public Vector3? RevisedRotation =>
        RevisionVector(
            AvfxTag.RevisedValuesRotX,
            AvfxTag.RevisedValuesRotY,
            AvfxTag.RevisedValuesRotZ,
            0
        );
    public Vector3? RevisedScale =>
        RevisionVector(
            AvfxTag.RevisedValuesScaleX,
            AvfxTag.RevisedValuesScaleY,
            AvfxTag.RevisedValuesScaleZ,
            1
        );
    public Vector3? RevisedColor =>
        RevisionVector(AvfxTag.RevisedValuesR, AvfxTag.RevisedValuesG, AvfxTag.RevisedValuesB, 1);
    public AvfxFade? FadeX => Fade(AvfxTag.FadeX);
    public AvfxFade? FadeY => Fade(AvfxTag.FadeY);
    public AvfxFade? FadeZ => Fade(AvfxTag.FadeZ);
    public IReadOnlyList<AvfxBlock> Schedulers => Root.All(AvfxTag.Scheduler);
    public IReadOnlyList<AvfxBlock> Timelines => Root.All(AvfxTag.Timeline);
    public IReadOnlyList<AvfxBlock> Emitters => Root.All(AvfxTag.Emitter);
    public IReadOnlyList<AvfxBlock> Particles => Root.All(AvfxTag.Particle);
    public IReadOnlyList<AvfxBlock> Effectors => Root.All(AvfxTag.Effector);
    public IReadOnlyList<AvfxBlock> Binders => Root.All(AvfxTag.Binder);
    public IReadOnlyList<string> Textures { get; }
    public IReadOnlyList<AvfxModel> Models { get; }

    #endregion
}

public readonly record struct AvfxKey(short Time, AvfxInterpolation Interpolation, Vector3 Data)
{
    public float Value => Data.Z;
}

public sealed record AvfxClip(AvfxTag Tag, int[] Integers, float[] Floats)
{
    public AvfxClipKind Kind =>
        Tag switch
        {
            AvfxTag.Kill => AvfxClipKind.Kill,
            AvfxTag.Reset => AvfxClipKind.Reset,
            AvfxTag.EndCommand => AvfxClipKind.End,
            AvfxTag.FadeIn => AvfxClipKind.FadeIn,
            AvfxTag.UnlockLoopPoint => AvfxClipKind.UnlockLoopPoint,
            AvfxTag.TriggerCommand => AvfxClipKind.Trigger,
            AvfxTag.RandomTrigger => AvfxClipKind.RandomTrigger,
            _ => AvfxClipKind.Unknown,
        };
}

public enum AvfxOrientation
{
    FixedX = 0,
    FixedY = 1,
    FixedZ = 2,
    Velocity = 3,
    UprightScreen = 4,
    Screen = 5,
    Camera = 6,
    ProjectedVelocity = 7,
    UprightCamera = 8,
    UprightParent = 9,
    Unspecified = 10,
}

public sealed class AvfxBlock
{
    #region Fields

    readonly byte[] b;
    readonly int start,
        end;
    readonly List<Block> children = [];
    Dictionary<AvfxTag, List<Block>>? fields;
    private readonly int scalarBits;
    private readonly AvfxKey[] keyframes;

    #endregion

    #region Properties

    public AvfxTag Tag { get; }
    public int Offset => start - 8;

    // The same numeric value describes different kinds depending on the owner block.
    public AvfxOrientation Orientation(AvfxOrientation fallback) =>
        (AvfxOrientation)Int(AvfxTag.RotationDirectionBaseType, (int)fallback);

    public AvfxParticleKind ParticleKind => (AvfxParticleKind)Int(AvfxTag.ParticleType);
    public AvfxEmitterKind EmitterKind => (AvfxEmitterKind)Int(AvfxTag.EmitterType);
    public AvfxEffectorKind EffectorKind => (AvfxEffectorKind)Int(AvfxTag.EffectorType);

    public int? Signed => end - start == 4 ? scalarBits : null;
    public float? Float => end - start == 4 ? BitConverter.Int32BitsToSingle(scalarBits) : null;
    public bool? Flag => end - start is 1 or 4 ? Integer(0) != 0 : null;
    public byte? FirstTextureIndex => FirstIndex(AvfxTag.TextureIndices);
    public int TextureIndex => Int(AvfxTag.TextureIndex, -1);
    public int ModelIndex =>
        FirstIndex(AvfxTag.ModelIndex) is byte index ? index : Int(AvfxTag.ModelIndexLegacy, -1);
    public AvfxBehaviour? Before => (AvfxBehaviour?)Get(AvfxTag.PreBehavior)?.Signed;
    public AvfxBehaviour? After => (AvfxBehaviour?)Get(AvfxTag.PostBehavior)?.Signed;
    public AvfxRandomKind? Randomization => (AvfxRandomKind?)Get(AvfxTag.Random)?.Signed;
    public IEnumerable<Block> TimelineItems => Items(AvfxTag.Item);
    public IEnumerable<Block> Triggers => Items(AvfxTag.Trigger);
    public IEnumerable<Block> ParticleItems => Items(AvfxTag.ChildParticles);
    public IEnumerable<Block> EmitterItems => Items(AvfxTag.ChildEmitters);
    public IReadOnlyList<Block> Children => children;

    #endregion

    internal AvfxBlock(AvfxTag tag, byte[] data, int begin, int limit)
    {
        (Tag, b, start, end) = (tag, data, begin, limit);
        scalarBits = (limit - begin) switch
        {
            >= 4 => BitConverter.ToInt32(data, begin),
            2 => BitConverter.ToInt16(data, begin),
            > 0 => data[begin],
            _ => 0,
        };
        keyframes = tag == AvfxTag.Keys ? ParseKeys(Data) : [];
    }

    private static AvfxKey[] ParseKeys(ReadOnlyMemory<byte> data)
    {
        const int stride = 16;
        if (data.Length % stride != 0)
            throw new InvalidDataException("Partial AVFX key");
        var reader = new AssetBuffer(data);
        return reader.Rows(
            0,
            data.Length / stride,
            stride,
            offset => new AvfxKey(
                reader.ReadInt16(offset),
                (AvfxInterpolation)reader.ReadInt16(offset + 2),
                reader.ReadVector3(offset + 4)
            )
        );
    }

    static bool Tiles(byte[] data, int p, int limit)
    {
        if (p == limit)
            return false;
        while (p < limit)
        {
            if (limit - p < 8 || data[p] == 0)
                return false;
            bool padding = false;
            for (int j = 0; j < 4; j++)
            {
                byte c = data[p + j];
                if (c == 0)
                    padding = true;
                else if (padding || c < 33 || c > 126)
                    return false;
            }
            int n = BitConverter.ToInt32(data, p + 4);
            p += 8;
            if (n < 0 || n > limit - p || ((n + 3) & ~3) > limit - p)
                return false;
            p += (n + 3) & ~3;
        }
        return true;
    }

    void Add(Block sub)
    {
        children.Add(sub);
        fields ??= [];
        if (!fields.TryGetValue(sub.Tag, out var list))
            fields.Add(sub.Tag, list = []);
        list.Add(sub);
    }

    internal void Parse(int depth, ref int left)
    {
        if (depth > 16 || depth == 0 && !Tiles(b, start, end))
            throw new InvalidDataException("Invalid AVFX block list");
        for (int p = start; p < end; )
        {
            if (--left < 0)
                throw new InvalidDataException("AVFX block limit");
            int n = BitConverter.ToInt32(b, p + 4);
            AvfxTag key = (AvfxTag)
                System.Buffers.Binary.BinaryPrimitives.ReadUInt32LittleEndian(b.AsSpan(p));
            p += 8;
            var sub = new Block(key, b, p, p + n);
            Add(sub);
            if (
                key
                    is not (
                        AvfxTag.Keys
                        or AvfxTag.Texture
                        or AvfxTag.Sound
                        or AvfxTag.Name
                        or AvfxTag.Clip
                    )
                && Tiles(b, p, p + n)
            )
                sub.Parse(depth + 1, ref left);
            p += (n + 3) & ~3;
        }
    }

    public IReadOnlyList<Block> All(AvfxTag key) =>
        fields != null && fields.TryGetValue(key, out var list) ? list : Array.Empty<Block>();

    // Each container repeats earlier items. The final related list also includes its predecessor.
    public IEnumerable<Block> Items(AvfxTag name)
    {
        var list = All(name);
        if (list.Count == 0 || list[^1].children.Count == 0)
            yield break;
        var parts = list[^1].children;
        AvfxTag first = parts[0].Tag;
        int skip = name switch
        {
            AvfxTag.Trigger => Items(AvfxTag.Item).Count(),
            AvfxTag.ChildEmitters => Items(AvfxTag.ChildParticles).Count(),
            _ => 0,
        };
        for (int i = 0; i < parts.Count; )
        {
            int j = i + 1;
            while (j < parts.Count && parts[j].Tag != first)
                j++;
            if (skip-- <= 0)
            {
                var entry = new Block(
                    name,
                    b,
                    parts[i].Offset,
                    j == parts.Count ? list[^1].end : parts[j].Offset
                );
                for (int k = i; k < j; k++)
                    entry.Add(parts[k]);
                yield return entry;
            }
            i = j;
        }
    }

    public IReadOnlyList<AvfxKey> Keys() => keyframes;

    public IEnumerable<AvfxClip> Clips() =>
        All(AvfxTag.Clip)
            .Select(block =>
            {
                int Word(int p) =>
                    block.end - block.start >= p + 4
                        ? BitConverter.ToInt32(block.b, block.start + p)
                        : 0;
                return new AvfxClip(
                    block.end - block.start >= 4
                        ? (AvfxTag)
                            System.Buffers.Binary.BinaryPrimitives.ReadUInt32BigEndian(block.Bytes)
                        : default,
                    Enumerable.Range(0, 4).Select(x => Word(4 + x * 4)).ToArray(),
                    Enumerable
                        .Range(0, 4)
                        .Select(x => BitConverter.Int32BitsToSingle(Word(20 + x * 4)))
                        .ToArray()
                );
            });

    public Block? Get(AvfxTag key) =>
        fields != null && fields.TryGetValue(key, out var a) ? a[0] : null;

    private byte? FirstIndex(AvfxTag key) =>
        Get(key) is { } field && field.end > field.start ? (byte)field.scalarBits : null;

    public int Int(AvfxTag key, int fallback = 0) => Get(key)?.Integer(fallback) ?? fallback;

    int Integer(int fallback) => end > start ? scalarBits : fallback;

    public string Path => Encoding.UTF8.GetString(b, start, end - start).Split('\0')[0];

    public float Scalar(AvfxTag key, float fallback = 0)
    {
        if (Get(key) is not { } field)
            return fallback;
        var value = BitConverter.Int32BitsToSingle(field.Integer(0));
        return float.IsFinite(value) ? value : fallback;
    }

    // A non-finite variation disables the random sample; a missing variation uses zero.
    public float LifeVariation => Get(AvfxTag.Life)?.Get(AvfxTag.ValRandom)?.Float ?? 0;
    public float Life => Get(AvfxTag.Life)?.Scalar(AvfxTag.Value) ?? 0;

    public float Value(AvfxTag name, float time, float fallback = 0, int channel = 2)
    {
        if ((uint)channel > 2)
            throw new ArgumentOutOfRangeException(nameof(channel));
        var curve = Get(name);
        if (curve?.Get(AvfxTag.Keys) is not { } keys)
            return fallback;
        var result = keys.Read(time, channel, curve, name == AvfxTag.Rgb);
        return float.IsFinite(result) ? result : fallback;
    }

    float Read(float time, int channel, Block curve, bool rgb)
    {
        int count = keyframes.Length;
        if (count < 1)
            return float.NaN;
        int Frame(int index) => keyframes[index].Time;
        float Data(int index, int component) => keyframes[index].Data[component];
        float At(int index) => Data(index, channel);
        if (count == 1)
            return At(0);
        int last = count - 1,
            period = Frame(last) - Frame(0);
        float delta = 0;
        if (period > 0 && (time < Frame(0) || time > Frame(last)))
        {
            bool before = time < Frame(0);
            var rule = (AvfxBehaviour)
                curve.Int(before ? AvfxTag.PreBehavior : AvfxTag.PostBehavior);
            if (rule is not (AvfxBehaviour.Repeat or AvfxBehaviour.Add))
                return before && rule is not (AvfxBehaviour.None or (AvfxBehaviour)255)
                    ? At(0)
                    : At(last);
            int loops = before
                ? -1 - (int)((Frame(0) - time) / period)
                : 1 + (int)((time - Frame(last)) / period);
            time -= loops * period;
            if (rule == AvfxBehaviour.Add)
                delta = loops * (At(last) - At(0));
        }
        int lo = 0,
            hi = count;
        while (lo + 1 < hi)
        {
            int mid = (lo + hi) / 2;
            if (Frame(mid) <= time)
                lo = mid;
            else
                hi = mid;
        }
        float a = At(lo);
        if (lo == last || time <= Frame(lo))
            return a + delta;
        // AVFX stores the segment type on its destination key. Scalar
        // curves store quantized out/in tangent weights in X and Y.
        var type = keyframes[hi].Interpolation;
        if (type == AvfxInterpolation.Step)
            return a + delta;
        int span = Frame(hi) - Frame(lo);
        float z = At(hi);
        if (span <= 0)
            return z + delta;
        float u = (time - Frame(lo)) / span;
        if (type != AvfxInterpolation.Spline || rgb)
            return float.Lerp(a, z, u) + delta;
        float Tangent(int k)
        {
            int prev = Math.Max(0, k - 1),
                next = Math.Min(last, k + 1);
            float Weight(int component) => unchecked((sbyte)(int)(Data(k, component) * 15)) / 15f;
            float rise = Weight(1) * (At(k) - At(prev)) + Weight(0) * (At(next) - At(k));
            return rise * span / Math.Max(1, Frame(next) - Frame(prev));
        }
        return float.Lerp(a, z, u * u * (3 - 2 * u))
            + u * (1 - u) * ((1 - u) * Tangent(lo) - u * Tangent(hi))
            + delta;
    }

    public Vector2 XY(AvfxTag name, float time, float fallback = 0)
    {
        var block = Get(name);
        if (block == null)
            return new(fallback);
        float x = block.Value(AvfxTag.AxisX, time, fallback),
            y = block.Value(AvfxTag.AxisY, time, fallback);
        return block.Int(AvfxTag.AxisConnection) switch
        {
            1 => new(x),
            2 or 4 or 5 => new(y),
            7 => new(block.Value(AvfxTag.AxisZ, time, fallback)),
            _ => new(x, y),
        };
    }

    public ReadOnlyMemory<byte> Data => b.AsMemory(start, end - start);
    public ReadOnlySpan<byte> Bytes => b.AsSpan(start, end - start);

    public Vector3 XYZ(AvfxTag name, float time, float fallback = 0, Vector3 random = default)
    {
        var block = Get(name);
        if (block == null)
            return new(fallback);
        var value = Axes(
            block.Int(AvfxTag.AxisConnection),
            block.Value(AvfxTag.AxisX, time, fallback),
            block.Value(AvfxTag.AxisY, time, fallback),
            block.Value(AvfxTag.AxisZ, time, fallback)
        );
        if (random == default)
            return value;
        return value
            + Axes(
                block.Int(AvfxTag.RandomAxisConnection),
                random.X * block.Value(AvfxTag.RandomX, time),
                random.Y * block.Value(AvfxTag.RandomY, time),
                random.Z * block.Value(AvfxTag.RandomZ, time)
            );
    }

    static Vector3 Axes(int mode, float x, float y, float z)
    {
        return mode switch
        {
            1 => new(x),
            2 => new(x, x, z),
            3 => new(x, y, x),
            4 => new(y),
            5 => new(y, y, z),
            6 => new(x, y, y),
            7 => new(z),
            8 => new(z, y, z),
            9 => new(x, z, z),
            _ => new(x, y, z),
        };
    }

    public Vector4 SimpleColor(float age)
    {
        if (Get(AvfxTag.Colors) is not { } colors || Get(AvfxTag.Frames) is not { } frames)
            return Vector4.One;
        int count = Math.Min(colors.Bytes.Length / 4, frames.Bytes.Length / 2);
        if (count == 0)
            return Vector4.One;
        Vector4 Color(int i)
        {
            var c = colors.Bytes[(i * 4)..];
            return new Vector4(c[0], c[1], c[2], c[3]) / 255;
        }
        int Frame(int i) => BitConverter.ToInt16(frames.Bytes[(i * 2)..]);
        for (int i = 1; i < count; i++)
            if (age <= Frame(i))
                return Vector4.Lerp(
                    Color(i - 1),
                    Color(i),
                    Math.Clamp((age - Frame(i - 1)) / Math.Max(1, Frame(i) - Frame(i - 1)), 0, 1)
                );
        return Color(count - 1);
    }

    public Vector4 Tint(float t, AvfxTag key = AvfxTag.Color)
    {
        var block = Get(key);
        if (block == null)
            return Vector4.One;
        float brightness = block.Value(AvfxTag.Brightness, t, 1);
        return new(
            block.Value(AvfxTag.Rgb, t, 1, 0) * brightness * block.Value(AvfxTag.ScaleRed, t, 1),
            block.Value(AvfxTag.Rgb, t, 1, 1) * brightness * block.Value(AvfxTag.ScaleGreen, t, 1),
            block.Value(AvfxTag.Rgb, t, 1, 2) * brightness * block.Value(AvfxTag.ScaleBlue, t, 1),
            block.Value(AvfxTag.Alpha, t, 1) * block.Value(AvfxTag.ScaleAlpha, t, 1)
        );
    }
}

public readonly record struct AvfxVertex(
    Vector4 Position,
    Vector4 Normal,
    Vector4 Tangent,
    uint Color,
    Vector2 Uv0,
    Vector2 Uv1,
    Vector2 Uv2,
    Vector2 Uv3
)
{
    public Vector4 NormalizedColor =>
        new Vector4(Color & 255, (Color >> 8) & 255, (Color >> 16) & 255, Color >> 24) / 255;
}

public readonly record struct AvfxTriangle(ushort A, ushort B, ushort C);

public readonly record struct AvfxEmission(Vector3 Position, Vector3 Normal, uint Color);

// Each stream is materialized at most once. Inspecting metadata or playing a
// texture-only effect must not expand every embedded model.
public sealed class AvfxModel
{
    #region Fields

    private readonly Lazy<AvfxVertex[]> vertices;
    private readonly Lazy<AvfxTriangle[]> triangles;
    private readonly Lazy<AvfxEmission[]> emissions;
    private readonly Lazy<ushort[]> order;

    #endregion

    #region Properties

    public AvfxVertex[] Vertices => vertices.Value;
    public AvfxTriangle[] Triangles => triangles.Value;
    public AvfxEmission[] Emissions => emissions.Value;
    public ushort[] Order => order.Value;
    internal int VertexCount { get; }
    internal int TriangleCount { get; }
    internal int EmissionCount { get; }
    internal int OrderCount { get; }

    #endregion

    internal AvfxModel(Block model)
    {
        const int vertexStride = 36,
            triangleStride = 6,
            emissionStride = 28,
            orderStride = 2;
        int Count(AvfxTag tag, int stride) =>
            model.Get(tag) is { } part && part.Data.Length % stride == 0
                ? part.Data.Length / stride
                : -1;
        VertexCount = Count(AvfxTag.DrawVertices, vertexStride);
        TriangleCount = Count(AvfxTag.VertexIndices, triangleStride);
        EmissionCount = Count(AvfxTag.EmissionVertices, emissionStride);
        OrderCount = Count(AvfxTag.VertexCount, orderStride);
        T[] Rows<T>(AvfxTag tag, int size, Func<AssetBuffer, int, T> read)
        {
            if (model.Get(tag) is not { } part)
                return [];
            var reader = new AssetBuffer(part.Data);
            if (reader.Length % size != 0)
                throw new InvalidDataException("Partial AVFX " + tag);
            return reader.Rows(0, reader.Length / size, size, offset => read(reader, offset));
        }
        vertices = new(() =>
            Rows(
                AvfxTag.DrawVertices,
                vertexStride,
                (reader, offset) =>
                {
                    float ReadHalf(int n) =>
                        (float)BitConverter.UInt16BitsToHalf(reader.ReadUInt16(offset + n));
                    Vector4 Signed(int n) =>
                        new(
                            reader.ReadByte(offset + n) - 128,
                            reader.ReadByte(offset + n + 1) - 128,
                            reader.ReadByte(offset + n + 2) - 128,
                            reader.ReadByte(offset + n + 3) - 128
                        );
                    return new AvfxVertex(
                        new(ReadHalf(0), ReadHalf(2), ReadHalf(4), ReadHalf(6)),
                        Signed(8),
                        Signed(12),
                        reader.ReadUInt32(offset + 16),
                        new(ReadHalf(20), ReadHalf(22)),
                        new(ReadHalf(24), ReadHalf(26)),
                        new(ReadHalf(28), ReadHalf(30)),
                        new(ReadHalf(32), ReadHalf(34))
                    );
                }
            )
        );
        triangles = new(() =>
            Rows(
                AvfxTag.VertexIndices,
                triangleStride,
                (reader, offset) =>
                    new AvfxTriangle(
                        reader.ReadUInt16(offset),
                        reader.ReadUInt16(offset + 2),
                        reader.ReadUInt16(offset + 4)
                    )
            )
        );
        emissions = new(() =>
            Rows(
                AvfxTag.EmissionVertices,
                emissionStride,
                (reader, offset) =>
                    new AvfxEmission(
                        reader.ReadVector3(offset),
                        reader.ReadVector3(offset + 12),
                        reader.ReadUInt32(offset + 24)
                    )
            )
        );
        order = new(() =>
            Rows(AvfxTag.VertexCount, orderStride, (reader, offset) => reader.ReadUInt16(offset))
        );
    }
}
