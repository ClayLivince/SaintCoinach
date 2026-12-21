#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace SaintCoinach.Inspection;

public enum ShaderStageKind : byte
{
    Vertex,
    Pixel,
    Geometry,
    Compute,
    Hull,
    Domain,
}

public enum ShaderBand
{
    Constant,
    Sampler,
    Texture,
    Uav,
}

public readonly record struct ShaderBinding(
    ShaderBand Band,
    uint Id,
    uint StringOffset,
    ushort StringLength,
    string? Name,
    ushort Kind,
    ushort Slot,
    ushort Size
);

public sealed class ShaderProgram
{
    #region Properties

    public ShaderStageKind Stage { get; }
    public int Offset { get; }
    public ReadOnlyMemory<byte> Blob { get; }
    public int Constants { get; }
    public int Samplers { get; }
    public int Textures { get; }
    public int Uavs { get; }
    public uint? Extra { get; }

    #endregion
    #region Fields

    readonly ReadOnlyMemory<byte> bindings,
        strings;
    private readonly Lazy<ShaderBinding[]> decodedBindings;
    static readonly UTF8Encoding Utf8 = new(false, true);

    #endregion

    internal ShaderProgram(
        AssetBuffer file,
        ShaderStageKind stage,
        int p,
        int header,
        int code,
        int names
    )
    {
        Stage = stage;
        int offset = file.ReadInt32(p),
            size = file.ReadInt32(p + 4);
        if (offset < 0 || size < 0 || offset > names - code - size)
            throw new InvalidDataException("Shader outside blob section");
        Offset = code + offset;
        Blob = file.Data.Slice(Offset, size);
        Constants = file.ReadUInt16(p + 8);
        Samplers = file.ReadUInt16(p + 10);
        if (header >= 16)
        {
            Uavs = file.ReadUInt16(p + 12);
            Textures = file.ReadUInt16(p + 14);
        }
        if (header == 20)
            Extra = file.ReadUInt32(p + 16);
        int length = 16 * (Constants + Samplers + Uavs + Textures);
        if (p > code - header - length)
            throw new InvalidDataException("Invalid shader binding table");
        bindings = file.Data.Slice(p + header, length);
        strings = file.Data[names..];
        decodedBindings = new(() => System.Linq.Enumerable.ToArray(ReadBindings()));
    }

    public IEnumerable<ShaderBinding> Bindings() => decodedBindings.Value;

    private IEnumerable<ShaderBinding> ReadBindings()
    {
        var reader = new AssetBuffer(bindings);
        for (int offset = 0; offset < reader.Length; offset += 16)
        {
            int index = offset / 16;
            var band =
                index < Constants ? ShaderBand.Constant
                : index < Constants + Samplers ? ShaderBand.Sampler
                : index < Constants + Samplers + Textures ? ShaderBand.Texture
                : ShaderBand.Uav;
            int at = reader.ReadInt32(offset + 4);
            ushort length = reader.ReadUInt16(offset + 8);
            string? name = null;
            if (at >= 0 && at <= strings.Length - length)
            {
                try
                {
                    name = Utf8.GetString(strings.Span.Slice(at, length));
                }
                catch (DecoderFallbackException) { }
            }
            yield return new(
                band,
                reader.ReadUInt32(offset),
                unchecked((uint)at),
                length,
                name,
                reader.ReadUInt16(offset + 10),
                reader.ReadUInt16(offset + 12),
                reader.ReadUInt16(offset + 14)
            );
        }
    }

    public ReadOnlyMemory<byte> Dxbc()
    {
        int offset = Blob.Span.IndexOf("DXBC"u8);
        if (offset < 0 || offset > Blob.Length - 32)
            return default;
        int length = new AssetBuffer(Blob).ReadInt32(offset + 24);
        return length >= 32 && length <= Blob.Length - offset
            ? Blob.Slice(offset, length)
            : default;
    }
}

public sealed record ShaderFile(
    uint Version,
    string DirectX,
    ShaderProgram[] Programs,
    ShaderSelectors? Package
)
{
    #region Properties
    public int CodeOffset { get; private init; }
    public int StringOffset { get; private init; }
    #endregion

    public static ShaderFile Read(ReadOnlyMemory<byte> data)
    {
        var reader = new AssetBuffer(data);
        bool package = reader.Tag(0) switch
        {
            "ShPk" => true,
            "ShCd" => false,
            _ => throw new InvalidDataException("Unknown shader format"),
        };
        uint version = reader.ReadUInt32(4);
        if (!package)
            version &= 0xffffff;
        int code = reader.ReadInt32(16),
            names = reader.ReadInt32(20);
        if (
            (
                package
                    ? reader.ReadInt32(12) != data.Length
                    : (uint)reader.ReadInt32(12) > data.Length
            )
            || code < 24
            || names < code
            || names > data.Length
        )
            throw new InvalidDataException("Invalid shader sections");
        int offset = package
            ? (
                version >= 0xe01 ? 88
                : version >= 0xd01 ? 84
                : 72
            )
            : 24;
        int header =
            package ? (version >= 0xd01 ? 20 : 16)
            : version >= 0x601 ? 20
            : 12;
        var programs = new List<ShaderProgram>();
        void Add(ShaderStageKind stage, int count)
        {
            if (count < 0 || count > 100000 || count > (code - offset) / header)
                throw new InvalidDataException("Invalid shader count");
            for (int j = 0; j < count; j++)
            {
                var program = new ShaderProgram(reader, stage, offset, header, code, names);
                programs.Add(program);
                offset +=
                    header
                    + 16 * (program.Constants + program.Samplers + program.Textures + program.Uavs);
            }
        }
        if (package)
        {
            Add(ShaderStageKind.Vertex, reader.ReadInt32(24));
            Add(ShaderStageKind.Pixel, reader.ReadInt32(28));
            if (version >= 0xd01)
            {
                Add(ShaderStageKind.Hull, reader.ReadInt32(72));
                Add(ShaderStageKind.Domain, reader.ReadInt32(76));
                Add(ShaderStageKind.Geometry, reader.ReadInt32(80));
            }
        }
        else
        {
            Add((ShaderStageKind)reader.ReadByte(7), 1);
            if (offset != code)
                throw new InvalidDataException("Unexpected SHCD metadata length");
        }
        return new(
            version,
            reader.Tag(8),
            programs.ToArray(),
            package ? ShaderSelectors.ReadTables(reader, code, names, version, offset) : null
        )
        {
            CodeOffset = code,
            StringOffset = names,
        };
    }
}
