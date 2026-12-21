using System.Buffers.Binary;
using System.Text;

namespace SaintCoinach.Schema.GameData;

/// <summary>Column data types as stored in an EXH file.</summary>
public enum ColumnType : ushort
{
    String = 0x00,
    Bool = 0x01,
    Int8 = 0x02,
    UInt8 = 0x03,
    Int16 = 0x04,
    UInt16 = 0x05,
    Int32 = 0x06,
    UInt32 = 0x07,
    Float32 = 0x09,
    Int64 = 0x0A,
    UInt64 = 0x0B,
    PackedBool0 = 0x19,
    PackedBool1 = 0x1A,
    PackedBool2 = 0x1B,
    PackedBool3 = 0x1C,
    PackedBool4 = 0x1D,
    PackedBool5 = 0x1E,
    PackedBool6 = 0x1F,
    PackedBool7 = 0x20,
}

public static class ColumnTypeNames
{
    /// <summary>Lower-case name, as used by EXDTooler's columns.yml.</summary>
    public static string ToName(this ColumnType type) => type.ToString().ToLowerInvariant();

    public static ColumnType Parse(string name) => Enum.Parse<ColumnType>(name, ignoreCase: true);
}

/// <summary>One column of an EXH: its declared position (index), type and byte offset in the row.</summary>
public readonly record struct ExcelColumn(int Index, ColumnType Type, ushort Offset);

/// <summary>Parsed EXH file (only what definition tooling needs).</summary>
public sealed class ExcelHeader
{
    public required string Name { get; init; }
    public required int Variant { get; init; }
    public required ushort FixedRowSize { get; init; }
    public required IReadOnlyList<ExcelColumn> Columns { get; init; }
    public required IReadOnlyList<(uint StartId, uint RowCount)> Pages { get; init; }
    public required IReadOnlyList<byte> Languages { get; init; }

    public static ExcelHeader Parse(string name, ReadOnlySpan<byte> data)
    {
        if (data.Length < 0x20 || Encoding.ASCII.GetString(data[..4]) != "EXHF")
            throw new InvalidDataException($"'{name}' is not an EXH file.");
        var rowSize = BinaryPrimitives.ReadUInt16BigEndian(data[0x06..]);
        var columnCount = BinaryPrimitives.ReadUInt16BigEndian(data[0x08..]);
        var pageCount = BinaryPrimitives.ReadUInt16BigEndian(data[0x0A..]);
        var languageCount = BinaryPrimitives.ReadUInt16BigEndian(data[0x0C..]);
        var variant = BinaryPrimitives.ReadUInt16BigEndian(data[0x10..]);

        var required = 0x20 + columnCount * 4 + pageCount * 8 + languageCount * 2;
        if (data.Length < required)
            throw new InvalidDataException(
                $"{name}: EXH needs {required} bytes, found {data.Length}."
            );
        if (variant is not (1 or 2))
            throw new InvalidDataException($"{name}: unsupported EXH variant {variant}.");
        var p = 0x20;
        var columns = new ExcelColumn[columnCount];
        for (var i = 0; i < columnCount; i++, p += 4)
            columns[i] = new ExcelColumn(
                i,
                (ColumnType)BinaryPrimitives.ReadUInt16BigEndian(data[p..]),
                BinaryPrimitives.ReadUInt16BigEndian(data[(p + 2)..])
            );

        var pages = new (uint, uint)[pageCount];
        for (var i = 0; i < pageCount; i++, p += 8)
            pages[i] = (
                BinaryPrimitives.ReadUInt32BigEndian(data[p..]),
                BinaryPrimitives.ReadUInt32BigEndian(data[(p + 4)..])
            );

        var languages = new byte[languageCount];
        for (var i = 0; i < languageCount; i++, p += 2)
            languages[i] = data[p];

        return new ExcelHeader
        {
            Name = name,
            Variant = variant,
            FixedRowSize = rowSize,
            Columns = columns,
            Pages = pages,
            Languages = languages,
        };
    }
}
