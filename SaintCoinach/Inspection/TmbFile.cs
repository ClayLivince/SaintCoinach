#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace SaintCoinach.Inspection;

public readonly record struct TimelineKey(
    bool Linear,
    float Time,
    float Rate,
    float Value,
    float In,
    float Out
);

public readonly record struct TimelineCondition(uint Operation, uint Value, float Float);

public readonly record struct TimelineCaption(int Enabled, int Milliseconds, int Unknown);

public sealed record TimelineCurve(
    byte Tag,
    byte Target,
    int Role,
    byte? Parent,
    TimelineKey[] Keys
)
{
    public int Channel => Tag & 63;

    public float? Sample(float time)
    {
        if (Keys.Length == 0)
            return null;
        if (time < Keys[0].Time)
            return Keys[0].Value;
        for (int i = 1; i < Keys.Length; i++)
        {
            var a = Keys[i - 1];
            var b = Keys[i];
            if (time >= b.Time)
                continue;
            float dt = time - a.Time,
                t = dt * a.Rate;
            if (a.Linear)
                return float.Lerp(a.Value, b.Value, t);
            return float.Lerp(a.Value, b.Value, t * t * (3 - 2 * t))
                + dt * (1 - t) * ((1 - t) * a.Out - t * b.In);
        }
        return Keys[^1].Value;
    }
}

public sealed record TimelineItem(string Tag, int Offset, ReadOnlyMemory<byte> Body)
{
    #region Properties

    public short? Id { get; init; }
    public short? Time { get; init; }
    public int? Duration
    {
        get => Instruction?.DurationFrames ?? field;
        init;
    }
    public int? AbilityDelay { get; init; }
    public uint? Participant { get; init; }
    public string? FaceLibrary { get; init; }
    public short[] References { get; init; } = [];
    public TimelineCondition[] Conditions { get; init; } = [];
    public int ConditionOffset { get; init; }
    public TimelineCurve[] Curves { get; init; } = [];
    public uint? TargetCount { get; init; }
    public TimelineCommand? Instruction { get; init; }
    public bool IsCommand => Tag is ['C', >= '0' and <= '9', >= '0' and <= '9', >= '0' and <= '9'];

    #endregion

    public IEnumerable<byte> Ancestors(byte target)
    {
        var visited = new HashSet<byte>();
        while (visited.Add(target))
        {
            var current =
                Curves.FirstOrDefault(curve => curve.Target == target)
                ?? throw new InvalidDataException($"Missing TMFC target {target} at 0x{Offset:X}");
            yield return target;
            if (current.Parent is not byte parent)
                yield break;
            target = parent;
        }
        throw new InvalidDataException("Circular TMFC hierarchy");
    }
}

public sealed partial class TmbFile
{
    #region Properties

    public TimelineItem[] Items { get; }
    public bool Wide { get; }
    public ReadOnlyMemory<byte> Data { get; }

    #endregion

    public static TmbFile Read(ReadOnlyMemory<byte> data) => new(new AssetBuffer(data));

    internal TmbFile(AssetBuffer source)
    {
        int fileLength = source.ReadInt32(4);
        if (source.Tag(0) != "TMLB" || fileLength < 12)
            throw new InvalidDataException("Invalid TMLB");
        var reader = source.Slice(0, fileLength);
        Data = reader.Data;
        int count = reader.ReadInt32(8);
        Wide =
            count > 0
            && !reader.Tag(12).All(c => char.IsAsciiLetterUpper(c) || char.IsAsciiDigit(c));
        int offset = Wide ? 32 : 12;
        Items = reader.Rows(
            offset,
            count,
            Wide ? 16 : 8,
            _ =>
            {
                int size = reader.ReadInt32(offset + 4);
                if (size < (Wide ? 16 : 8))
                    throw new InvalidDataException("Short TMLB item");
                var body = reader.Slice(offset + 8, size - 8);
                var item = new TimelineItem(reader.Tag(offset), offset, body.Data);
                offset += size;
                return Wide ? item : Decode(reader, item, body);
            }
        );
    }

    // Preserve repeated references and independent time origins. Reachability does
    // not imply that conditions pass or that an actor is bound to the scene.
    public IEnumerable<(TimelineItem Actor, TimelineItem Track, TimelineItem Command)> Reachable()
    {
        var ids = Items.Where(item => item.Id.HasValue).ToLookup(item => item.Id!.Value);
        foreach (var list in Items.Where(item => item.Tag == "TMAL"))
        foreach (
            var actor in list.References.SelectMany(id => ids[id]).Where(item => item.Tag == "TMAC")
        )
        foreach (
            var track in actor
                .References.SelectMany(id => ids[id])
                .Where(item => item.Tag == "TMTR")
        )
        foreach (
            var cmd in track.References.SelectMany(id => ids[id]).Where(item => item.IsCommand)
        )
            yield return (actor, track, cmd);
    }

    private static TimelineItem Decode(AssetBuffer b, TimelineItem item, AssetBuffer v)
    {
        int origin = item.Offset + 8;
        short[] Ids(int f) =>
            v.ReadInt32(f) == 0
                ? []
                : b.Rows(origin + v.ReadInt32(f), v.ReadInt32(f + 4), 2, b.ReadInt16);
        switch (item.Tag)
        {
            case "TMDH":
                return item with { Id = v.ReadInt16(0), Duration = v.ReadInt16(4) };
            case "TMPP":
                return item with
                {
                    FaceLibrary = v.ReadInt32(0) == 0 ? null : b.Text(origin + v.ReadInt32(0)),
                };
            case "TMAL":
                return item with { References = Ids(0) };
            case "TMAC":
                return item with
                {
                    Id = v.ReadInt16(0),
                    Time = v.ReadInt16(2),
                    AbilityDelay = v.ReadInt32(4),
                    Participant = v.ReadUInt32(8),
                    References = Ids(12),
                };
            case "TMTR":
                int offset = v.Length >= 16 ? v.ReadInt32(12) : 0,
                    c = origin + offset;
                return item with
                {
                    Id = v.ReadInt16(0),
                    Time = v.ReadInt16(2),
                    References = Ids(4),
                    ConditionOffset = offset,
                    Conditions =
                        offset == 0
                            ? []
                            : b.Rows(
                                c + 8,
                                b.ReadInt32(c + 4),
                                12,
                                recordOffset => new TimelineCondition(
                                    b.ReadUInt32(recordOffset),
                                    b.ReadUInt32(recordOffset + 4),
                                    b.ReadSingle(recordOffset + 8)
                                )
                            ),
                };
            case "TMFC":
                return item with
                {
                    Id = v.ReadInt16(0),
                    Time = v.ReadInt16(2),
                    Duration = v.ReadInt32(16),
                    TargetCount = v.ReadUInt32(12),
                    Curves =
                        v.ReadInt32(4) == 0
                            ? []
                            : b.Rows(
                                origin + 4 + v.ReadInt32(4),
                                v.ReadInt32(8),
                                16,
                                recordOffset => new TimelineCurve(
                                    b.ReadByte(recordOffset + 4),
                                    b.ReadByte(recordOffset + 6),
                                    (b.ReadUInt16(recordOffset + 4) >> 6) & 31,
                                    b.ReadByte(recordOffset + 7) == 255
                                        ? null
                                        : b.ReadByte(recordOffset + 7),
                                    b.ReadInt32(recordOffset + 8) == 0
                                        ? []
                                        : b.Rows(
                                            recordOffset + b.ReadInt32(recordOffset + 8),
                                            b.ReadInt32(recordOffset + 12),
                                            24,
                                            k => new TimelineKey(
                                                b.ReadInt32(k) != 0,
                                                b.ReadSingle(k + 4),
                                                b.ReadSingle(k + 8),
                                                b.ReadSingle(k + 12),
                                                b.ReadSingle(k + 16),
                                                b.ReadSingle(k + 20)
                                            )
                                        )
                                )
                            ),
                };
        }
        if (!item.IsCommand)
            return item;
        return item with
        {
            Id = v.ReadInt16(0),
            Time = v.ReadInt16(2),
            Instruction = ReadCommand(item.Tag, b, v, origin),
        };
    }
}
