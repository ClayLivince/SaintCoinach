#nullable enable
using System;
using System.Buffers.Binary;
using SaintCoinach.Inspection;

namespace SaintCoinach.Graphics;

public readonly record struct TextureReference(string Path, ushort Flags)
{
    public bool Dx11 => (Flags & 0x8000) != 0;
}

public readonly record struct MaterialSet(string Name, ushort Index);

public sealed class MtrlFile
{
    #region Fields
    private readonly Lazy<MaterialColor[]> colors;
    #endregion

    #region Properties

    public MaterialHeader Header { get; }
    public MaterialMetadataHeader Metadata { get; }
    public uint Version => Header.Version;
    public string Shader { get; }
    public uint ShaderFlags => Metadata.ShaderFlags;
    public TextureReference[] Textures { get; }
    public MaterialSet[] UvSets { get; }
    public MaterialSet[] ColorSets { get; }
    internal byte[] AdditionalBytes { get; }
    internal byte[] ColorBytes { get; }
    internal byte[] ShaderBytes { get; }
    public ReadOnlyMemory<byte> AdditionalData => AdditionalBytes;
    public ReadOnlyMemory<byte> ColorTable => ColorBytes;
    public uint TableFlags { get; }
    public bool DeclaresColorTable => (TableFlags & 4) != 0;
    public bool DeclaresDyeTable => (TableFlags & 8) != 0;
    public MaterialShaderKey[] ShaderKeys { get; }
    public MaterialConstant[] Constants { get; }
    public MaterialTextureParameter[] Samplers { get; }
    public ReadOnlyMemory<byte> ShaderData => ShaderBytes;
    public MaterialColor[] Colors => colors.Value;

    #endregion

    public float[]? ConstantValues(MaterialConstant constant)
    {
        if (constant.Offset > ShaderData.Length - constant.Size)
            return null;
        var reader = new AssetBuffer(ShaderData);
        return reader.Rows(constant.Offset, constant.Size / 4, 4, reader.ReadSingle);
    }

    public static MtrlFile Read(byte[] bytes) => new(bytes);

    // Some tools only supply the MTRL prefix, up to the end of the color table.
    // Both readers must use the same offsets and additional-data flags.
    internal static (ReadOnlyMemory<byte> Extra, ReadOnlyMemory<byte> Table, uint Flags) ReadTables(
        AssetBuffer reader,
        MaterialHeader header
    )
    {
        int offset = header.AdditionalDataOffset;
        var extra = reader.Slice(offset, header.AdditionalDataSize).Data;
        var table = reader.Slice(offset + extra.Length, header.DataSetSize).Data;
        uint flags = extra.Length < 4 ? 0 : BinaryPrimitives.ReadUInt32LittleEndian(extra.Span);
        return (extra, table, flags);
    }

    private MtrlFile(byte[] bytes)
    {
        var reader = new AssetBuffer(bytes);
        reader.Check(0, 16);

        int cursor = 0;
        Header = bytes.ToStructure<MaterialHeader>(ref cursor);
        int maps = 16 + 4 * Header.TextureCount;
        int colorSetsOffset = maps + 4 * Header.UvSetCount;
        int start = colorSetsOffset + 4 * Header.ColorSetCount;
        var strings = reader.Slice(start, Header.StringsSize);
        string Name(int offset) => strings.Text(reader.ReadUInt16(offset));
        Shader = Name(10);
        Textures = reader.Rows(
            16,
            Header.TextureCount,
            4,
            offset => new TextureReference(Name(offset), reader.ReadUInt16(offset + 2))
        );
        MaterialSet Set(int offset) => new(Name(offset), reader.ReadUInt16(offset + 2));
        UvSets = reader.Rows(maps, Header.UvSetCount, 4, Set);
        ColorSets = reader.Rows(colorSetsOffset, Header.ColorSetCount, 4, Set);
        var tables = ReadTables(reader, Header);
        AdditionalBytes = tables.Extra.ToArray();
        ColorBytes = tables.Table.ToArray();
        TableFlags = tables.Flags;
        colors = new(() => MaterialColor.Decode(ColorTable, TableFlags));
        cursor = Header.AdditionalDataOffset + Header.AdditionalDataSize + Header.DataSetSize;
        reader.Check(cursor, 12);

        Metadata = bytes.ToStructure<MaterialMetadataHeader>(ref cursor);
        reader.Check(
            cursor,
            8 * (Metadata.ShaderKeyCount + Metadata.ConstantCount)
                + 12 * Metadata.ParameterMappingCount
                + Metadata.DataSize
        );
        ShaderKeys = bytes.ToStructures<MaterialShaderKey>(Metadata.ShaderKeyCount, ref cursor);
        Constants = bytes.ToStructures<MaterialConstant>(Metadata.ConstantCount, ref cursor);
        Samplers = reader.Rows(
            cursor,
            Metadata.ParameterMappingCount,
            12,
            offset => new MaterialTextureParameter
            {
                ParameterId = reader.ReadUInt32(offset),
                Flags = reader.ReadUInt32(offset + 4),
                TextureIndex = reader.ReadByte(offset + 8),
            }
        );
        ShaderBytes = reader.Slice(cursor + Samplers.Length * 12, Metadata.DataSize).Data.ToArray();
    }
}
