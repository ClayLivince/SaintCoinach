#nullable enable
using System;
using System.IO;
using System.Linq;
using System.Numerics;

namespace SaintCoinach.Inspection;

public readonly record struct DyeRule(uint Template, uint Channel, uint Fields);

public sealed record MaterialColor(float[] Values, DyeRule? Dye)
{
    public Vector3 Diffuse => new(Values[0], Values[1], Values[2]);
    public Vector3 Specular => new(Values[4], Values[5], Values[6]);
    public Vector3 Emissive => new(Values[8], Values[9], Values[10]);
    public float? Roughness => Values.Length == 32 ? Values[16] : null;
    public float? Metalness => Values.Length == 32 ? Values[18] : null;

    float At(int i) => i < Values.Length ? Values[i] : 0;

    #region Properties

    public float SheenRate => At(12);
    public float SheenTint => At(13);
    public float SheenAperture => At(14);
    public float Anisotropy => At(19);
    public float SphereMask => At(21);
    public ushort ShaderIndex => (ushort)Math.Clamp(At(24), 0, 65535);
    public ushort TileIndex => (ushort)Math.Clamp(At(25) * 64, 0, 65535);
    public float TileAlpha => At(26);
    public ushort SphereIndex => (ushort)Math.Clamp(At(27), 0, 65535);
    public Vector4 TileTransform => new(At(28), At(29), At(30), At(31));

    #endregion

    public static MaterialColor[] Read(ReadOnlyMemory<byte> material)
    {
        var reader = new AssetBuffer(material);
        reader.Check(0, 16);
        var header = System.Runtime.InteropServices.MemoryMarshal.Read<Graphics.MaterialHeader>(
            material.Span
        );
        var tables = Graphics.MtrlFile.ReadTables(reader, header);
        return Decode(tables.Table, tables.Flags);
    }

    internal static MaterialColor[] Decode(ReadOnlyMemory<byte> data, uint flags)
    {
        int width = ((flags >> 4) & 255) switch
        {
            0 or 0x42 => 16,
            0x53 => 32,
            _ => 0,
        };
        var table = new AssetBuffer(data);
        if (width == 0)
            return [];
        return table.Rows(
            0,
            Math.Min(width, table.Length / (2 * width)),
            2 * width,
            offset =>
            {
                int recordOffset = 2 * width * width + offset / 16;
                DyeRule? dye = null;
                if (recordOffset <= table.Length - width / 8)
                {
                    uint bits =
                        width == 16
                            ? table.ReadUInt16(recordOffset)
                            : table.ReadUInt32(recordOffset);
                    dye =
                        width == 16
                            ? new(bits >> 5, 0, bits & 31)
                            : new((bits >> 16) & 2047, (bits >> 27) & 3, bits & 4095);
                }
                return new MaterialColor(
                    table.Rows(
                        offset,
                        width,
                        2,
                        x => (float)BitConverter.UInt16BitsToHalf(table.ReadUInt16(x))
                    ),
                    dye
                );
            }
        );
    }
}

public sealed record StainColumn(int Width, ReadOnlyMemory<byte> Data)
{
    public Vector3 Value(int stain)
    {
        if (stain is < 1 or > 254)
            throw new ArgumentOutOfRangeException(nameof(stain));
        if (Data.Length == 0 || stain == 254 && Data.Length != Width && Data.Length != Width * 254)
            return default;
        int index =
            Data.Length == Width ? 0
            : Data.Length == Width * 254 ? stain - 1
            : Data.Span[Data.Length - 254 + stain] - 1;
        if (
            index < 0
            || (
                Data.Length != Width
                && Data.Length != Width * 254
                && index >= (Data.Length - 254) / Width
            )
        )
            return default;
        int p = index * Width;
        float Read(int offset) => (float)BitConverter.ToHalf(Data.Span[(p + offset)..]);
        return new(Read(0), Width == 6 ? Read(2) : 0, Width == 6 ? Read(4) : 0);
    }
}

public sealed record StainTemplate(uint Key, StainColumn[] Columns)
{
    public static byte[] Apply(
        byte[] table,
        MaterialColor[] colors,
        System.Collections.Generic.IReadOnlyDictionary<uint, StainTemplate> templates,
        int first,
        int second
    )
    {
        byte[]? result = null;
        ReadOnlySpan<int> modern = [0, 4, 8, 3, 18, 16, 12, 13, 14, 19, 27, 21];
        ReadOnlySpan<int> legacy = [0, 4, 8, 7, 3];
        foreach (var (i, row) in colors.Index())
        {
            if (
                row.Dye is not { Template: > 0 } rule
                || !templates.TryGetValue(rule.Template, out var template)
            )
                continue;
            int stain = rule.Channel switch
            {
                0 => first,
                1 => second,
                _ => 0,
            };
            if (stain is < 1 or > 254)
                continue;
            var fields = row.Values.Length == 16 ? legacy : modern;
            for (int j = 0; j < Math.Min(fields.Length, template.Columns.Length); j++)
            {
                if ((rule.Fields & (1u << j)) == 0)
                    continue;
                var value = template.Columns[j].Value(stain);
                for (int k = 0; k < (j < 3 ? 3 : 1); k++)
                {
                    int pos = 2 * (i * row.Values.Length + fields[j] + k);
                    if (pos > table.Length - 2)
                        throw new InvalidDataException("Dye outside color table");
                    result ??= (byte[])table.Clone();
                    BitConverter.TryWriteBytes(result.AsSpan(pos), (Half)value[k]);
                }
            }
        }
        return result ?? table;
    }

    public static StainTemplate[] Read(ReadOnlyMemory<byte> data) => StmFile.Read(data).Rows;
}

public sealed record StmFile(StainTemplate[] Rows)
{
    public static StmFile Read(ReadOnlyMemory<byte> data) => new(ReadRows(data));

    private static StainTemplate[] ReadRows(ReadOnlyMemory<byte> data)
    {
        var reader = new AssetBuffer(data);
        if (reader.ReadUInt16(0) != 0x534d)
            throw new InvalidDataException("Invalid STM");
        int count = reader.ReadUInt16(4);
        int columns = (reader.ReadByte(6), reader.ReadByte(7)) switch
        {
            (0, 0) => 5,
            (3, 9) => 12,
            _ => throw new InvalidDataException("Unsupported STM shape"),
        };
        return reader.Rows(
            8,
            count,
            4,
            offset =>
            {
                int start = checked(8 + 8 * count + 2 * reader.ReadInt32(offset + count * 4));
                int origin = start + 2 * columns,
                    pos = origin;
                return new StainTemplate(
                    reader.ReadUInt32(offset),
                    reader.Rows(
                        start,
                        columns,
                        2,
                        recordOffset =>
                        {
                            int width = recordOffset - start < 6 ? 6 : 2;
                            int end = origin + reader.ReadUInt16(recordOffset) * 2;
                            var block = reader.Slice(pos, end - pos);
                            int n = block.Length;
                            if (
                                n != 0
                                && n != width
                                && n != 254 * width
                                && (n < 254 || (n - 254) % width != 0)
                            )
                                throw new InvalidDataException("Invalid STM column");
                            pos = end;
                            return new StainColumn(width, block.Data);
                        }
                    )
                );
            }
        );
    }
}
