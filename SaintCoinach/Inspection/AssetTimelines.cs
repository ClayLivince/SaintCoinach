#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using SaintCoinach.Graphics.Effect;
using SaintCoinach.Graphics.Preview;

namespace SaintCoinach.Inspection;

public enum TimelineReferenceKind
{
    Motion,
    Effect,
    Sound,
}

public readonly record struct VisibilityCue(int Frame, int Frames, float From, float To)
{
    public float Sample(float frame) =>
        float.Lerp(From, To, Math.Clamp((frame - Frame) / Frames, 0, 1));
}

public sealed record TimelineEvent(
    TimelineReferenceKind Type,
    string Value,
    int Frame,
    int Duration,
    EffectPlacement? Placement
)
{
    #region Properties

    public int SoundIndex { get; init; }
    public MotionTiming? Timing { get; init; }

    #endregion
}

public sealed partial class AssetInspector
{
    AssetNode[] Vfx()
    {
        var doc = AvfxFile.Read(bytes);
        relatedFiles.UnionWith(doc.Textures.Where(path => !string.IsNullOrWhiteSpace(path)));
        AssetNode Row(AvfxBlock block)
        {
            var tag = block.Tag;
            int offset = block.Offset,
                data = offset + 8,
                n = block.Bytes.Length;
            string label = tag switch
            {
                AvfxTag.Scheduler => "Scheduler",
                AvfxTag.Timeline => "Timeline",
                AvfxTag.Emitter => "Emitter",
                AvfxTag.Particle => "Particle",
                AvfxTag.Effector => "Effector",
                AvfxTag.Binder => "Binder",
                AvfxTag.Texture => "Texture",
                AvfxTag.Model => "Model",
                AvfxTag.Version => "Version",
                AvfxTag.SchedulerCount => "Scheduler count",
                AvfxTag.TimelineCount => "Timeline count",
                AvfxTag.EmitterCount => "Emitter count",
                AvfxTag.ParticleCount => "Particle count",
                AvfxTag.TextureCount => "Texture count",
                AvfxTag.ModelCount => "Model count",
                AvfxTag.EffectorCount => "Effector count",
                AvfxTag.BinderCount => "Binder count",
                _ => tag.WireName(),
            };
            bool nested = block.Children.Count != 0;
            if (tag == AvfxTag.Keys && n > 0)
                return new AssetNode(
                    "Curve keys",
                    () =>
                        block
                            .Keys()
                            .Select(key => new AssetNode(
                                $"Frame {key.Time}   {key.Interpolation}   {key.Data}"
                            ))
                );
            else if (tag == AvfxTag.TextureIndices && n > 0)
                return new AssetNode(
                    "Texture indices",
                    () =>
                        Enumerable
                            .Range(0, n)
                            .Select(index => new AssetNode(
                                $"#{index}   Texture {block.Bytes[index]}"
                            ))
                );
            else if (nested)
                return new(
                    $"{label}   ·   {n:N0} bytes   @ 0x{offset:X}",
                    () => block.Children.Select(Row)
                );
            else if (n == 4)
            {
                string value =
                    tag.WireName().StartsWith('b') && block.Signed is 0 or 1
                        ? block.Flag.ToString()!
                    : tag == AvfxTag.Version ? $"0x{block.Signed:X8}"
                    : $"{block.Signed}   /   {block.Float:G6}";
                return new($"{label}   {value}");
            }
            else if (
                n > 4
                && ReadByte(data) is >= 32 and <= 126
                && Text(data, Math.Min(n, 512)).Contains('/')
            )
                return Link(label, Text(data, Math.Min(n, 512)));
            else
                return new($"{label}   ({n} bytes)   {Hex(data, n)}");
        }
        return [new($"AVFX   version {doc.Version:X}"), .. doc.Root.Children.Select(Row)];
    }

    IEnumerable<AssetNode> Records(
        int p,
        int count,
        int end,
        Func<int, int> length,
        Func<int, int, AssetNode> format
    )
    {
        if (count < 0 || count > 200000)
            throw new InvalidDataException("Invalid record count");
        var positions = new int[count];
        for (int i = 0; i < count; i++)
        {
            positions[i] = p;
            int size = length(p);
            if (size <= 0 || size > end - p)
                throw new InvalidDataException($"Invalid size at 0x{p:X}");
            p += size;
        }
        return AssetNode.Pages(count, i => format(positions[i], i));
    }

    public static IEnumerable<(TimelineReferenceKind Type, string Value, int Frame)> TimelinePaths(
        byte[] data
    ) => TimelineEvents(data).Select(e => (e.Type, e.Value, e.Frame));

    public static (TimelineEvent[] Events, VisibilityCue[] Visibility)? ReadActionTimeline(
        IO.PackCollection packs,
        string key
    )
    {
        if (
            string.IsNullOrEmpty(key)
            || !packs.TryGetFile("chara/action/" + key + ".tmb", out var file)
            || file.CommonHeader.Length > 4 << 20
        )
            return null;
        var cues = new List<VisibilityCue>();
        var events = ReadTimeline(file.GetData(), cues).ToArray();
        return (events, cues.OrderBy(c => c.Frame).ToArray());
    }

    public static IEnumerable<TimelineEvent> TimelineEvents(byte[] data) =>
        ReadTimeline(data, null);

    public static VisibilityCue[] TimelineVisibility(byte[] data)
    {
        var cues = new List<VisibilityCue>();
        foreach (var _ in ReadTimeline(data, cues)) { }
        return cues.OrderBy(c => c.Frame).ToArray();
    }

    public readonly record struct HeldProp(long Model, int Start, int End);

    public sealed record PapTimeline(
        Graphics.PapFile.Clip Clip,
        int Offset,
        ReadOnlyMemory<byte> Data
    )
    {
        public TmbFile Read() => TmbFile.Read(Data);
    }

    public static IEnumerable<PapTimeline> PapTimelines(byte[] pap)
    {
        int pos = Graphics.PapFile.ReadHeader(pap).ParametersOffset;
        foreach (var clip in Graphics.PapFile.ReadClips(pap))
        {
            if (pos >= pap.Length)
                yield break;
            if (pos > pap.Length - 12 || !pap.AsSpan(pos, 4).SequenceEqual("TMLB"u8))
                throw new InvalidDataException($"Invalid PAP timeline at {pos:X}");
            int length = BitConverter.ToInt32(pap, pos + 4);
            if (length < 12 || length > pap.Length - pos)
                throw new InvalidDataException("Invalid PAP timeline size");
            yield return new(clip, pos, pap.AsMemory(pos, length));
            // Alignment is relative to the first block, not to the file.
            pos += (length + 3) & ~3;
        }
    }

    public static HeldProp[] HeldProps(byte[] pap, int clipIndex)
    {
        try
        {
            foreach (var timeline in PapTimelines(pap))
            {
                if (timeline.Clip.Index != clipIndex)
                    continue;
                if (
                    timeline.Data.Length > 4 << 20
                    || (
                        timeline.Data.Span.IndexOf("C198"u8) < 0
                        && timeline.Data.Span.IndexOf("C043"u8) < 0
                    )
                )
                    break;
                var props = new List<HeldProp>();
                foreach (var _ in ReadTimeline(timeline.Data.ToArray(), null, props)) { }
                return props.ToArray();
            }
        }
        catch (InvalidDataException)
        {
            return [];
        }
        return [];
    }

    static IEnumerable<TimelineEvent> ReadTimeline(
        byte[] data,
        List<VisibilityCue>? cues,
        List<HeldProp>? props = null
    )
    {
        if (data.Length < 12 || !data.AsSpan().StartsWith("TMLB"u8))
            yield break;
        TmbFile document;
        try
        {
            document = TmbFile.Read(data);
        }
        catch (InvalidDataException)
        {
            yield break;
        }
        if (document.Wide)
            yield break;
        // Keep the original flat API's first-track timing. The graph retains every reference.
        var trackTimes = new Dictionary<short, int>();
        foreach (var track in document.Items.Where(x => x.Tag == "TMTR"))
        foreach (short id in track.References)
            trackTimes.TryAdd(id, track.Time.GetValueOrDefault());
        foreach (var item in document.Items)
        {
            if (!item.IsCommand)
                continue;
            int frame =
                item.Time.GetValueOrDefault()
                + trackTimes.GetValueOrDefault(item.Id.GetValueOrDefault());
            int duration = Math.Clamp(item.Duration.GetValueOrDefault(), 0, 36000);
            switch (item.Instruction)
            {
                case TimelineCommand.Sound { Path: { Length: > 0 } sound, SoundIndex: int index }:
                    yield return new TimelineEvent(
                        TimelineReferenceKind.Sound,
                        sound,
                        frame,
                        0,
                        null
                    )
                    {
                        SoundIndex = index,
                    };
                    break;
                case TimelineCommand.Prop prop:
                    AddProp(prop.ModelId, prop.BodyId, prop.Variant, prop.Duration, frame);
                    break;
                case TimelineCommand.Weapon weapon:
                    AddProp(
                        weapon.WeaponId,
                        weapon.BodyId,
                        weapon.VariantId,
                        weapon.Duration,
                        frame
                    );
                    break;
                case TimelineCommand.Fade
                {
                    Filter: null,
                    FadeTime: int length,
                    StartVisibility: float from,
                    EndVisibility: float to
                }
                    when item.Body.Length >= 24
                        && length is > 0 and <= 36000
                        && from is >= 0 and <= 1
                        && to is >= 0 and <= 1:
                    cues?.Add(new(frame, length, from, to));
                    break;
                case TimelineCommand.Motion { MotionPath: { Length: > 0 } path }:
                    yield return new TimelineEvent(
                        TimelineReferenceKind.Motion,
                        path,
                        frame,
                        duration,
                        null
                    );
                    break;
                case TimelineCommand.TimedMotion { MotionPath: { Length: > 0 } path } motion:
                    yield return new TimelineEvent(
                        TimelineReferenceKind.Motion,
                        path,
                        frame,
                        duration,
                        null
                    )
                    {
                        Timing =
                            ((motion.Flags ?? 0) & 255) != 0 && duration > 0
                                ? MotionTiming.Create(
                                    duration,
                                    motion.AnimationStart ?? 0,
                                    motion.AnimationEnd ?? 0
                                )
                                : null,
                    };
                    break;
                case TimelineCommand.Effect { Path: { Length: > 0 } path } effect:
                    yield return new TimelineEvent(
                        TimelineReferenceKind.Effect,
                        path,
                        frame,
                        duration,
                        item.Body.Length >= 64 ? Placement(effect) : null
                    );
                    break;
                case TimelineCommand.LoopEffect { Path: { Length: > 0 } path } loop:
                    yield return new TimelineEvent(
                        TimelineReferenceKind.Effect,
                        path,
                        frame,
                        0,
                        loop.BindId1 is short id
                            ? new EffectPlacement(
                                Vector3.One,
                                default,
                                default,
                                Vector4.One,
                                new(loop.BindOrigin1 ?? 0, loop.BindType1 ?? 0, id),
                                default
                            )
                            : null
                    );
                    break;
            }
        }
        void AddProp(short? model, short? body, int? variant, int? duration, int frame)
        {
            if (
                model is null or 0
                || body is null or 0
                || variant == null
                || duration is not (> 0 and <= 36000)
            )
                return;
            long key =
                (ushort)model.Value
                | ((long)(ushort)body.Value << 16)
                | ((long)variant.Value << 32);
            props?.Add(new(key, frame, frame + duration.Value));
        }
    }

    static EffectPlacement Placement(TimelineCommand.Effect effect)
    {
        static Vector3 Triple(float[]? values, Vector3 fallback = default)
        {
            if (values is not [var x, var y, var z])
                return fallback;
            var v = new Vector3(x, y, z);
            return v.LengthSquared() < 1e10f ? v : fallback;
        }
        var scale = Triple(effect.Scale, Vector3.One);
        var color = effect.Rgba is [var r, var g, var b, var a]
            ? new Vector4(r, g, b, a)
            : Vector4.One;
        return new(
            scale == Vector3.Zero ? Vector3.One : scale,
            Triple(effect.Rotation),
            Triple(effect.Position),
            color.LengthSquared() < 1e10f ? color : Vector4.One,
            new(effect.BindOrigin1 ?? 0, effect.BindType1 ?? 0, effect.BindId1 ?? 0),
            new(effect.BindOrigin2 ?? 0, effect.BindType2 ?? 0, effect.BindId2 ?? 0)
        );
    }

    AssetNode[] Pap()
    {
        var header = SaintCoinach.Graphics.PapFile.ReadHeader(bytes);
        var clips = SaintCoinach.Graphics.PapFile.ReadClips(bytes);
        int havok = header.HavokDataOffset,
            footer = header.ParametersOffset;
        return
        [
            new(
                header.IsLegacy
                    ? $"Legacy PAP   0x{ReadUInt32(4):X8}"
                    : $"PAP   model {header.ModelId}   type {header.ModelType}   variant {header.Variant}   v{ReadUInt32(4):X}"
            ),
            new(
                $"Animations   ({clips.Length:N0})",
                () =>
                    AssetNode.Pages(
                        clips.Length,
                        i =>
                        {
                            var clip = clips[i];
                            return new(
                                $"#{i}   {clip.Name}   type {clip.Type}   Havok {clip.Index}   face {clip.IsFace}"
                            );
                        }
                    )
            ),
            footer - havok <= 8
                ? new("No embedded Havok animation")
                : new(
                    $"Havok   0x{havok:X}   {footer - havok:N0} bytes",
                    () => new Havok(bytes, havok, footer).Inspect()
                ),
            new(
                $"Timelines   0x{footer:X}",
                () =>
                    PapTimelines(bytes)
                        .Select(
                            (t, i) =>
                                new AssetNode(
                                    $"Timeline {i}   {t.Clip.Name}   @ 0x{t.Offset:X}",
                                    () => TimelineNodes(t.Read(), t.Offset)
                                )
                        )
            ),
        ];
    }

    AssetNode[] Layout()
    {
        var doc = UldFile.Read(bytes);
        AssetNode Nodes(UldNode[] nodes) =>
            ListNode(
                "Nodes",
                nodes,
                n =>
                    new(
                        $"Node {n.Id}   type {n.Type}   parent {n.Parent}   child {n.Child}",
                        () =>
                            [
                                new(
                                    $"Next {n.Next}   previous {n.Previous}   tab {n.TabIndex}   priority {n.Priority}   {n.Flags}"
                                ),
                                new(
                                    $"Position {n.X}, {n.Y}   size {n.Width} x {n.Height}   origin {n.OriginX}, {n.OriginY}"
                                ),
                                new(
                                    $"Scale {n.ScaleX}, {n.ScaleY}   rotation {n.Rotation}   timeline {n.Timeline}   clip {n.ClipCount}"
                                ),
                                new(
                                    $"Multiply {n.MultiplyR}, {n.MultiplyG}, {n.MultiplyB}   add {n.AddR}, {n.AddG}, {n.AddB}   alpha {n.Alpha}"
                                ),
                                new(n.Payload?.ToString() ?? $"{n.Raw.Length - 88} payload bytes"),
                            ]
                    )
            );
        AssetNode Frames(string title, UldAnimation[] rows) =>
            ListNode(
                title,
                rows,
                a =>
                    ListNode(
                        $"Frames {a.Start} to {a.End}",
                        a.Groups,
                        k => new($"{k.Usage}   {k.Kind}   keys {k.Count}   stride {k.Stride}")
                    )
            );
        return
        [
            new("ULD   " + doc.Version),
            ListNode(
                "Textures",
                doc.Textures,
                t => Link($"#{t.Id}   icon {t.Icon}   theme {t.ThemeMask}", t.Path)
            ),
            ListNode(
                "Parts",
                doc.PartLists,
                g => ListNode($"Part {g.Id}", g.Parts, p => new(p.ToString()))
            ),
            ListNode(
                "Components",
                doc.Components,
                c =>
                    new(
                        $"#{c.Id}   {c.Kind}   input mask {c.IgnoreInput}   drag {c.DragArrow}   drop {c.DropArrow}",
                        () => [Nodes(c.Nodes)]
                    )
            ),
            ListNode(
                "Timelines",
                doc.Timelines,
                t =>
                    new(
                        $"Timeline {t.Id}",
                        () => [Frames("Animations", t.Animations), Frames("Labels", t.Labels)]
                    )
            ),
            ListNode(
                "Widgets",
                doc.Widgets,
                w =>
                    new(
                        $"Widget {w.Id}   ({w.X}, {w.Y})   alignment {w.Alignment}   theme {w.ThemedAssets}",
                        () => [Nodes(w.Nodes)]
                    )
            ),
        ];
    }
}
