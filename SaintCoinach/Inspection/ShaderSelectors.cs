#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace SaintCoinach.Inspection;

public readonly record struct PackageKey(uint Id, uint Default);

public readonly record struct PackageParameter(uint Id, ushort Offset, ushort Size);

public readonly record struct PackageResource(
    uint Id,
    string Name,
    ushort Kind,
    ushort Slot,
    ushort Size
)
{
    public uint StringOffset { get; init; }
    public ushort StringLength { get; init; }

    internal static PackageResource FromBinding(ShaderBinding binding) =>
        new(
            binding.Id,
            binding.Name ?? throw new InvalidDataException("Invalid shader binding name"),
            binding.Kind,
            binding.Slot,
            binding.Size
        )
        {
            StringOffset = binding.StringOffset,
            StringLength = binding.StringLength,
        };
}

public readonly record struct PackagePass(
    uint Id,
    uint Vertex,
    uint Pixel,
    uint Geometry,
    uint Hull,
    uint Domain
);

public sealed record PackageNode(
    uint Id,
    ReadOnlyMemory<byte> Slots,
    uint[] Keys,
    PackagePass[] Passes
);

public sealed record AliasGroup(ushort Index, ushort Count, uint[] Data);

public sealed record AliasCluster(uint Id, AliasGroup[] Groups);

public sealed record ShaderSelectors(
    PackageParameter[] Parameters,
    ReadOnlyMemory<byte> Defaults,
    PackageResource[] Constants,
    PackageResource[] Samplers,
    PackageResource[] Textures,
    PackageResource[] Uavs,
    PackageKey[] SystemKeys,
    PackageKey[] SceneKeys,
    PackageKey[] MaterialKeys,
    uint Technique,
    uint Subview,
    PackageNode[] Nodes,
    (uint Selector, uint Node)[] Aliases,
    AliasCluster[] Clusters
)
{
    #region Properties

    public uint ParameterBufferSize { get; init; }

    #endregion

    // Aliases and full nodes share the same selector space. A full node takes precedence.
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<
        ShaderSelectors,
        Lazy<Dictionary<uint, PackageNode>>
    > nodeIndexes = new();

    private Dictionary<uint, PackageNode> IndexNodes()
    {
        var index = new Dictionary<uint, PackageNode>(Nodes.Length + Aliases.Length);
        foreach (var node in Nodes)
            index.TryAdd(node.Id, node);
        foreach (var alias in Aliases)
            if (alias.Node < Nodes.Length)
                index.TryAdd(alias.Selector, Nodes[alias.Node]);
        return index;
    }

    public float[] DefaultValues()
    {
        var reader = new AssetBuffer(Defaults);
        return reader.Rows(0, reader.Length / 4, 4, reader.ReadSingle);
    }

    public PackageNode? Resolve(
        IReadOnlyDictionary<uint, uint> material,
        IReadOnlyDictionary<uint, uint> draw,
        uint subview,
        uint? technique = null
    )
    {
        static uint Combine(IEnumerable<uint> values)
        {
            uint id = 0,
                power = 1;
            foreach (var value in values)
            {
                id = unchecked(id + power * value);
                power = unchecked(power * 31);
            }
            return id;
        }
        uint Group(PackageKey[] keys) =>
            Combine(
                keys.Select(k =>
                    draw.GetValueOrDefault(k.Id, material.GetValueOrDefault(k.Id, k.Default))
                )
            );
        uint id = Combine([
            Group(SystemKeys),
            Group(SceneKeys),
            Group(MaterialKeys),
            Combine([technique ?? Technique, subview]),
        ]);
        return nodeIndexes
            .GetValue(this, static selectors => new(selectors.IndexNodes))
            .Value.GetValueOrDefault(id);
    }

    public static ShaderSelectors Read(ReadOnlyMemory<byte> data) =>
        ShaderFile.Read(data).Package ?? throw new InvalidDataException("Expected SHPK");

    // ShaderFile already validated and advanced past the variable-length program records.
    internal static ShaderSelectors ReadTables(
        AssetBuffer file,
        int code,
        int strings,
        uint version,
        int p
    )
    {
        var reader = file.Slice(0, code);
        reader.Check(p, 0);
        bool wide = version >= 0xD01,
            clustered = version >= 0xE01;
        T[] Take<T>(int count, int stride, Func<int, T> read)
        {
            var result = reader.Rows(p, count, stride, read);
            p += count * stride;
            return result;
        }
        PackageResource[] Resources(int count) =>
            Take(
                count,
                16,
                recordOffset =>
                {
                    int name = strings + reader.ReadInt32(recordOffset + 4);
                    ushort length = reader.ReadUInt16(recordOffset + 8);
                    if (name < strings)
                        throw new InvalidDataException("Bad resource name");
                    return new PackageResource(
                        reader.ReadUInt32(recordOffset),
                        Encoding.UTF8.GetString(file.Slice(name, length).Data.Span),
                        reader.ReadUInt16(recordOffset + 10),
                        reader.ReadUInt16(recordOffset + 12),
                        reader.ReadUInt16(recordOffset + 14)
                    )
                    {
                        StringOffset = (uint)(name - strings),
                        StringLength = length,
                    };
                }
            );
        PackageKey[] Keys(int field) =>
            Take(
                reader.ReadInt32(field),
                8,
                recordOffset => new PackageKey(
                    reader.ReadUInt32(recordOffset),
                    reader.ReadUInt32(recordOffset + 4)
                )
            );
        var parameters = Take(
            reader.ReadUInt16(36),
            8,
            recordOffset => new PackageParameter(
                reader.ReadUInt32(recordOffset),
                reader.ReadUInt16(recordOffset + 4),
                reader.ReadUInt16(recordOffset + 6)
            )
        );
        int bufferSize = reader.ReadInt32(32);
        var defaults = reader.Slice(p, reader.ReadUInt16(38) == 0 ? 0 : bufferSize).Data;
        p += defaults.Length;
        var constants = Resources(reader.ReadInt32(40));
        var samplers = Resources(reader.ReadUInt16(44));
        var textures = Resources(reader.ReadUInt16(46));
        var uavs = Resources(reader.ReadInt32(48));
        var system = Keys(52);
        var scene = Keys(56);
        var material = Keys(60);
        uint technique = reader.ReadUInt32(p),
            subview = reader.ReadUInt32(p + 4);
        p += 8;
        int prefix = wide ? 32 : 24,
            keyCount = system.Length + scene.Length + material.Length + 2;
        var nodes = reader.Rows(
            p,
            reader.ReadInt32(64),
            prefix + 4 * keyCount,
            _ =>
            {
                int head = p;
                p += prefix;
                var keys = Take(keyCount, 4, reader.ReadUInt32);
                var passes = Take(
                    reader.ReadInt32(head + 4),
                    wide ? 24 : 12,
                    recordOffset => new PackagePass(
                        reader.ReadUInt32(recordOffset),
                        reader.ReadUInt32(recordOffset + 4),
                        reader.ReadUInt32(recordOffset + 8),
                        wide ? reader.ReadUInt32(recordOffset + 12) : uint.MaxValue,
                        wide ? reader.ReadUInt32(recordOffset + 16) : uint.MaxValue,
                        wide ? reader.ReadUInt32(recordOffset + 20) : uint.MaxValue
                    )
                );
                return new PackageNode(
                    reader.ReadUInt32(head),
                    reader.Data.Slice(head + 8, prefix - 8),
                    keys,
                    passes
                );
            }
        );
        var aliases = Take(
            reader.ReadInt32(68),
            8,
            recordOffset => (reader.ReadUInt32(recordOffset), reader.ReadUInt32(recordOffset + 4))
        );
        var clusters = reader.Rows(
            p,
            clustered ? reader.ReadInt32(84) : 0,
            16,
            _ =>
            {
                int head = p;
                p += 16;
                return new AliasCluster(
                    reader.ReadUInt32(head),
                    Take(
                        reader.ReadInt32(head + 8),
                        392,
                        recordOffset => new AliasGroup(
                            reader.ReadUInt16(recordOffset),
                            reader.ReadUInt16(recordOffset + 2),
                            reader.Rows(recordOffset + 4, 97, 4, reader.ReadUInt32)
                        )
                    )
                );
            }
        );
        if (p != reader.Length)
            throw new InvalidDataException(
                $"Unexpected SHPK metadata end {p:X} vs {reader.Length:X}"
            );
        return new(
            parameters,
            defaults,
            constants,
            samplers,
            textures,
            uavs,
            system,
            scene,
            material,
            technique,
            subview,
            nodes,
            aliases,
            clusters
        )
        {
            ParameterBufferSize = (uint)bufferSize,
        };
    }
}
