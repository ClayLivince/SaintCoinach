#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using SaintCoinach.Graphics.Lgb;

namespace SaintCoinach.Inspection;

public readonly record struct SceneFilter(
    uint Key,
    ushort TerritoryType,
    ushort ContentFinderCondition
);

public readonly record struct ObjectBehaviourReference(
    LayerKind Kind,
    uint InstanceId,
    string Path
);

public sealed record LayoutGroup(int Id, string Name, LayoutLayer[] Layers);

public sealed record LayoutLayer(
    int Offset,
    LgbGroup.HeaderData Header,
    string Name,
    LayoutObject[] Objects
)
{
    #region Properties
    public ObjectBehaviourReference[] Behaviours { get; init; } = [];
    public uint Id => Header.LayerId;
    public bool Visible => Header.Visible != 0;
    public ushort FestivalId => Header.FestivalId;
    public ushort FestivalPhaseId => Header.FestivalPhaseId;
    #endregion
}

public readonly record struct LayoutObject(ReadOnlyMemory<byte> Source, int Offset, int End)
{
    public LayerInstance Read() => LayerInstance.Read(Source, Offset, End);
}

// Lay out every table first. The next object in a layer's list need not follow it in the file.
public sealed class LayoutFile
{
    #region Properties

    internal LgbFile.HeaderData? LayerGroupHeader { get; }
    public string Kind { get; }
    public LayoutGroup[] Groups { get; }
    public string[] GroupPaths { get; } = [];
    public SceneFilter[] Filters { get; } = [];
    public LvbFile? Settings { get; }
    public uint[] General { get; } = [];
    public uint SunTiltDegrees => General.Length > 4 ? General[4] : 0;

    #endregion

    public SceneHandlers Handlers() => SceneHandlers.Read(data);

    public SceneTimeline[] Timelines() => Kind == "LGB1" ? [] : SceneTimeline.Read(data);

    #region Fields

    readonly ReadOnlyMemory<byte> data;

    #endregion

    public static LayoutFile Read(ReadOnlyMemory<byte> data) => new(data);

    LayoutFile(ReadOnlyMemory<byte> bytes)
    {
        data = bytes;
        var reader = new AssetBuffer(data);
        Kind = reader.Tag(0);
        var (section, body) = reader.LayerSection();
        var bounds = new HashSet<int> { data.Length };
        int Rel(int start, int field) => reader.Check(checked(start + reader.ReadInt32(field)), 0);
        string Name(int start, int relative) =>
            relative == 0 ? "" : reader.Text(checked(start + relative));
        int[] heaps;
        if (Kind == "LGB1")
        {
            // The section and its body may each have leading padding.
            Span<byte> header = stackalloc byte[Marshal.SizeOf<LgbFile.HeaderData>()];
            data.Span[..12].CopyTo(header);
            data.Span.Slice(section, 8).CopyTo(header[12..]);
            data.Span.Slice(body, 16).CopyTo(header[20..]);
            LayerGroupHeader = MemoryMarshal.Read<LgbFile.HeaderData>(header);
            heaps = [body];
        }
        else
        {
            heaps = reader.Rows(Rel(body, body), reader.ReadInt32(body + 4), 16, offset => offset);
            bounds.UnionWith(heaps);
            for (int j = 0; j < 16 && body + 4 * j <= reader.Length - 4; j++)
            {
                int delta = reader.ReadInt32(body + 4 * j);
                if (delta > 0 && delta <= reader.Length - body)
                    bounds.Add(body + delta);
            }
            int table = Rel(body, body + 20);
            GroupPaths = reader.Rows(
                table,
                reader.ReadInt32(body + 24),
                4,
                recordOffset => Name(table, reader.ReadInt32(recordOffset))
            );
            int filterOffset = reader.ReadInt32(body + 12);
            if (filterOffset > 0)
            {
                int filters = reader.Check(checked(body + filterOffset), 8);
                Filters = reader.Rows(
                    Rel(filters, filters),
                    reader.ReadInt32(filters + 4),
                    28,
                    offset => new SceneFilter(
                        reader.ReadUInt32(offset + 4),
                        reader.ReadUInt16(offset + 16),
                        reader.ReadUInt16(offset + 18)
                    )
                );
            }
            int settingsOffset = reader.ReadInt32(body + 8);
            if (settingsOffset > 0)
            {
                int g = reader.Check(checked(body + settingsOffset), 0);
                General = new uint[24];
                for (int j = 0; j < 24 && g + 4 * j <= reader.Length - 4; j++)
                    General[j] = reader.ReadUInt32(g + 4 * j);
                Settings = LvbFile.ReadSettings(reader, g);
            }
        }
        int[] Directory(int offset, int relative, int count)
        {
            int table = reader.Check(checked(offset + relative), 0);
            return reader.Rows(table, count, 4, recordOffset => Rel(table, recordOffset));
        }
        LgbGroup.HeaderData LayerHeader(int offset)
        {
            // Only the first 28 bytes are common to every client. Never read an
            // old optional field from the instance directory of a shorter layer.
            reader.Check(offset, 28);
            int size = reader.ReadInt32(offset + 8);
            if (size < 28 && size != 0)
                throw new InvalidDataException("Invalid layer header length");
            Span<byte> header = stackalloc byte[Marshal.SizeOf<LgbGroup.HeaderData>()];
            header.Clear();
            int length = Math.Min(header.Length, Math.Max(size, 28));
            data.Span.Slice(reader.Check(offset, length), length).CopyTo(header);
            return MemoryMarshal.Read<LgbGroup.HeaderData>(header);
        }
        ObjectBehaviourReference[] ReadBehaviours(int layer, LgbGroup.HeaderData header)
        {
            // Optional LGB table. Each string offset is relative to its own 12-byte record.
            if (Kind != "LGB1" || header.EntriesOffset < 44 || header.BehaviourCount == 0)
                return [];
            if (header.BehaviourTableOffset < header.EntriesOffset || header.BehaviourCount < 0)
                throw new InvalidDataException("Invalid layer behaviour directory.");
            return reader.Rows(
                checked(layer + header.BehaviourTableOffset),
                header.BehaviourCount,
                12,
                row => new ObjectBehaviourReference(
                    (LayerKind)reader.ReadInt32(row),
                    reader.ReadUInt32(row + 4),
                    Name(row, reader.ReadInt32(row + 8))
                )
            );
        }

        var plans = heaps
            .Select(group =>
            {
                int id = LayerGroupHeader?.GroupId ?? reader.ReadInt32(group);
                int name = LayerGroupHeader?.NameOffset ?? reader.ReadInt32(group + 4);
                int table = LayerGroupHeader?.LayerTableOffset ?? reader.ReadInt32(group + 8);
                int count = LayerGroupHeader?.GroupCount ?? reader.ReadInt32(group + 12);
                var layers = Directory(group, table, count)
                    .Select(layer =>
                    {
                        bounds.Add(layer);
                        var header = LayerHeader(layer);
                        int[] entries = Directory(layer, header.EntriesOffset, header.EntryCount);
                        bounds.UnionWith(entries);
                        return (layer, header, entries);
                    })
                    .ToArray();
                return (id, name: Name(group, name), layers);
            })
            .ToArray();
        var ordered = bounds.Order().ToArray();
        var ends = new Dictionary<int, int>();
        for (int j = 1; j < ordered.Length; j++)
            ends[ordered[j - 1]] = ordered[j];
        LayoutObject Object(int start)
        {
            if (!ends.TryGetValue(start, out int end) || end - start < 48)
                throw new InvalidDataException($"Truncated instance at {start:X}");
            return new(data, start, end);
        }
        Groups = plans
            .Select(plan => new LayoutGroup(
                plan.id,
                plan.name,
                plan.layers.Select(layer => new LayoutLayer(
                        layer.layer,
                        layer.header,
                        Name(layer.layer, layer.header.GroupNameOffset),
                        layer.entries.Select(Object).ToArray()
                    )
                    {
                        Behaviours = ReadBehaviours(layer.layer, layer.header),
                    })
                    .ToArray()
            ))
            .ToArray();
    }
}
