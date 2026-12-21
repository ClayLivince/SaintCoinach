#nullable enable
using System;
using System.IO;
using System.Linq;
using System.Numerics;

namespace SaintCoinach.Inspection;

public sealed record CutsceneNode(
    string Tag,
    int Offset,
    int DeclaredSize,
    ReadOnlyMemory<byte> Body,
    CutsceneContent Content
);

// The raw node body always remains available, including unknown and unconfirmed layouts.
public abstract record CutsceneContent
{
    public sealed record Resources(CutsceneResource[] Items) : CutsceneContent;

    public sealed record Sheet(string Name) : CutsceneContent;

    public sealed record Participants(CutsceneParticipant[] Items) : CutsceneContent;

    public sealed record Groups(CutsceneGroup[] Items) : CutsceneContent;

    public sealed record Links(CutsceneLink[] Items) : CutsceneContent;

    public sealed record Tracks(CutsceneTrack[] Items) : CutsceneContent;

    public sealed record Timeline(TmbFile File) : CutsceneContent;

    public sealed record InvalidTimeline(string Reason) : CutsceneContent;

    public sealed record Unknown : CutsceneContent;
}

public sealed record CutsceneResource(string Path, uint Unknown);

public sealed record CutsceneScene(string Level, Vector3 Origin, (uint, uint)[] Entries)
    : CutsceneContent;

public sealed record CutsceneParticipant(LayerInstance Instance)
{
    public LayerKind Kind => Instance.Kind;
    public uint Id => Instance.Id;
    public string Name => Instance.Name;
    public Vector3 Position => Instance.Position;
    public Vector3 Rotation => Instance.Rotation;
    public Vector3 Scale => Instance.Scale;
    public ReadOnlyMemory<byte> Payload => Instance.Payload;
}

public sealed record CutsceneGroup(uint Id, (uint, uint, uint)[] Records);

public enum CutsceneLinkKind
{
    Entry,
    Exit,
    Timeline,
    Join,
}

public sealed record CutsceneRoute(int[] Predicate, int[] Targets);

public sealed record CutsceneLink(
    int Offset,
    int DataOffset,
    CutsceneLinkKind Kind,
    int Timeline,
    ushort Flags,
    ushort Inputs,
    CutsceneRoute[] Routes
);

public sealed record CutsceneTrack(
    uint Lane,
    uint Id,
    uint Unknown1,
    uint Unknown2,
    float[] Values
);

public sealed record CutbFile(CutsceneNode[] Nodes)
{
    public static CutbFile Read(ReadOnlyMemory<byte> data)
    {
        try
        {
            return Parse(data);
        }
        catch (InvalidDataException) when (data.Length >= 12 && data.Span.StartsWith("CUTB"u8))
        {
            // Some client chunks were expanded as text after offsets had been written.
            // Only undo an exact file-wide LF to CRLF conversion, then validate again.
            var bytes = data.Span;
            int expected = BitConverter.ToInt32(bytes[4..]);
            if (expected < 12 || expected >= bytes.Length)
                throw;
            int added = 0;
            for (int i = 0; i < bytes.Length; i++)
                if (bytes[i] == 10)
                {
                    if (i == 0 || bytes[i - 1] != 13)
                        throw;
                    added++;
                }
            if (bytes.Length - added != expected)
                throw;
            var restored = new byte[expected];
            for (int i = 0, j = 0; i < bytes.Length; i++)
                if (bytes[i] != 13 || i + 1 == bytes.Length || bytes[i + 1] != 10)
                    restored[j++] = bytes[i];
            return Parse(restored) with { RestoredLineEndings = true };
        }
    }

    #region Properties

    public bool RestoredLineEndings { get; private init; }

    #endregion

    static CutbFile Parse(ReadOnlyMemory<byte> data)
    {
        var file = new AssetBuffer(data);
        if (file.Tag(0) != "CUTB")
            throw new InvalidDataException("Invalid CUTB");
        var directory = file.Rows(
            12,
            file.ReadInt32(8),
            16,
            offset =>
            {
                string tag = file.Tag(offset);
                int start = checked(offset + 8 + file.ReadInt32(offset + 8));
                int declared = file.ReadInt32(offset + 12);
                int size = tag == "CTCB" ? file.ReadInt32(start) : declared;
                file.Check(start, size);
                return (tag, start, declared, size);
            }
        );
        int end = 12 + directory.Length * 16;
        foreach (var (_, start, _, size) in directory.OrderBy(x => x.start))
        {
            if (start < end && size != 0)
                throw new InvalidDataException("Overlapping CUTB regions");
            end = Math.Max(end, start + size);
        }
        return new(
            directory
                .Select(entry =>
                {
                    var (tag, start, declared, size) = entry;
                    var reader = file.Slice(start, size);
                    CutsceneContent content = tag switch
                    {
                        "CTRL" => new CutsceneContent.Resources(
                            reader.Rows(
                                reader.ReadInt32(0),
                                reader.ReadInt32(4),
                                8,
                                recordOffset => new CutsceneResource(
                                    reader.Text(recordOffset + reader.ReadInt32(recordOffset)),
                                    reader.ReadUInt32(recordOffset + 4)
                                )
                            )
                        ),
                        "CTIS" => new CutsceneContent.Sheet(reader.Text(reader.ReadInt32(0))),
                        "CTDS" => new CutsceneScene(
                            reader.Text(reader.ReadInt32(0)),
                            reader.ReadVector3(16),
                            reader.Rows(
                                84,
                                reader.ReadInt32(64),
                                8,
                                recordOffset =>
                                    (
                                        reader.ReadUInt32(recordOffset),
                                        reader.ReadUInt32(recordOffset + 4)
                                    )
                            )
                        ),
                        "CTAL" => new CutsceneContent.Participants(Participants(reader)),
                        "CTPA" => new CutsceneContent.Groups(
                            reader.Rows(
                                reader.ReadInt32(0),
                                reader.ReadInt32(4),
                                12,
                                recordOffset => new CutsceneGroup(
                                    reader.ReadUInt32(recordOffset),
                                    reader.Rows(
                                        reader.ReadInt32(0) + reader.ReadInt32(recordOffset + 4),
                                        reader.ReadInt32(recordOffset + 8),
                                        12,
                                        k =>
                                            (
                                                reader.ReadUInt32(k),
                                                reader.ReadUInt32(k + 4),
                                                reader.ReadUInt32(k + 8)
                                            )
                                    )
                                )
                            )
                        ),
                        "CTEX" when Tracks(reader) is { } tracks => new CutsceneContent.Tracks(
                            tracks
                        ),
                        "CTCB" when Links(reader) is { } links => new CutsceneContent.Links(links),
                        "CTTL" => ReadTimeline(reader.Data),
                        _ => new CutsceneContent.Unknown(),
                    };
                    return new CutsceneNode(tag, start, declared, reader.Data, content);
                })
                .ToArray()
        );
    }

    // The directory has already validated the region. Give each independent TMLB
    // its own expansion budget so a corrupt reference cannot exhaust its siblings.
    private static CutsceneContent ReadTimeline(ReadOnlyMemory<byte> data)
    {
        try
        {
            return new CutsceneContent.Timeline(TmbFile.Read(data));
        }
        catch (Exception error) when (error is InvalidDataException or OverflowException)
        {
            return new CutsceneContent.InvalidTimeline(error.Message);
        }
    }

    private static CutsceneParticipant[] Participants(AssetBuffer b)
    {
        int table = b.ReadInt32(8);
        var starts = b.Rows(
            table,
            b.ReadInt32(12),
            4,
            recordOffset => table + b.ReadInt32(recordOffset)
        );
        return starts
            .Select(
                (offset, i) =>
                {
                    int end = i + 1 == starts.Length ? b.Length : starts[i + 1];
                    return new CutsceneParticipant(LayerInstance.Parse(b, offset, end, 0));
                }
            )
            .ToArray();
    }

    // CTCB is a graph of 24-byte records starting at byte zero. Both tables
    // inside a route are relative to that route, not to the start of the block.
    private static CutsceneLink[]? Links(AssetBuffer reader)
    {
        const int stride = 24;
        if (reader.Length < stride)
            return null;
        int size = reader.ReadInt32(16);
        if (size < stride || size % stride != 0 || size > reader.Length)
            return null;
        try
        {
            return reader.Rows(
                0,
                size / stride,
                stride,
                offset => new CutsceneLink(
                    offset,
                    reader.ReadInt32(offset),
                    (CutsceneLinkKind)reader.ReadInt32(offset + 4),
                    reader.ReadInt32(offset + 8),
                    reader.ReadUInt16(offset + 12),
                    reader.ReadUInt16(offset + 14),
                    reader.Rows(
                        checked(offset + reader.ReadInt32(offset + 16)),
                        reader.ReadInt32(offset + 20),
                        16,
                        route => new CutsceneRoute(
                            reader.Rows(
                                checked(route + reader.ReadInt32(route)),
                                reader.ReadInt32(route + 4),
                                4,
                                reader.ReadInt32
                            ),
                            reader.Rows(
                                checked(route + reader.ReadInt32(route + 8)),
                                reader.ReadInt32(route + 12),
                                4,
                                reader.ReadInt32
                            )
                        )
                    )
                )
            );
        }
        catch (Exception error)
            when (error is InvalidDataException or OverflowException or ArgumentOutOfRangeException)
        {
            // Preserve the raw node for an unsupported graph layout.
            return null;
        }
    }

    private static CutsceneTrack[]? Tracks(AssetBuffer b)
    {
        if (b.Length < 40 || b.ReadInt32(20) <= 0 || b.ReadInt32(20) > (b.Length - 40) / 24)
            return null;
        int n = b.ReadInt32(20);
        var starts = b.Rows(40, n, 24, recordOffset => 40 + b.ReadInt32(recordOffset + 4));
        if (starts[0] != 40 + 24 * n)
            return null;
        for (int i = 0; i < n; i++)
            if (
                starts[i] % 4 != 0
                || starts[i] >= b.Length
                || (i > 0 && starts[i] <= starts[i - 1])
            )
                return null;
        return starts
            .Select(
                (offset, i) =>
                {
                    int recordOffset = 40 + 24 * i,
                        end = i + 1 == n ? b.Length : starts[i + 1];
                    return new CutsceneTrack(
                        b.ReadUInt32(recordOffset),
                        b.ReadUInt32(recordOffset + 8),
                        b.ReadUInt32(recordOffset + 12),
                        b.ReadUInt32(recordOffset + 16),
                        b.Rows(offset, (end - offset) / 4, 4, b.ReadSingle)
                    );
                }
            )
            .ToArray();
    }
}
