using System.Buffers.Binary;
using SaintCoinach.Schema.GameData;

namespace SaintCoinach.Schema.Layout;

/// <summary>
/// Column structure of one sheet: what definitions are verified against.
/// Columns are in EXH (declaration) order; <see cref="OffsetOrder"/> gives the byte-offset order
/// EXDSchema uses.
/// </summary>
public sealed class SheetLayout
{
    public string Name { get; }
    public ushort? FixedRowSize { get; init; }
    public bool IsSubrow { get; }
    public IReadOnlyList<ExcelColumn> Columns { get; }

    /// <summary>Column indices sorted by (offset, type): position n in EXDSchema = column OffsetOrder[n].</summary>
    public IReadOnlyList<int> OffsetOrder { get; }

    /// <summary>JAMCRC32 over big-endian (type, offset) pairs, identical to EXDTools/Lumina column hashes.</summary>
    public uint Fingerprint { get; }

    public SheetLayout(string name, bool isSubrow, IReadOnlyList<ExcelColumn> columns)
    {
        Name = name;
        IsSubrow = isSubrow;
        Columns = columns;
        OffsetOrder = columns
            .OrderBy(c => c.Offset)
            .ThenBy(c => (ushort)c.Type)
            .Select(c => c.Index)
            .ToArray();
        Fingerprint = ComputeFingerprint(columns);
    }

    public static SheetLayout FromHeader(ExcelHeader header) =>
        new(header.Name, header.Variant == 2, header.Columns)
        {
            FixedRowSize = header.FixedRowSize,
        };

    public static uint ComputeFingerprint(IReadOnlyList<ExcelColumn> columns)
    {
        var buffer = new byte[columns.Count * 4];
        for (var i = 0; i < columns.Count; i++)
        {
            BinaryPrimitives.WriteUInt16BigEndian(buffer.AsSpan(i * 4), (ushort)columns[i].Type);
            BinaryPrimitives.WriteUInt16BigEndian(buffer.AsSpan(i * 4 + 2), columns[i].Offset);
        }
        return Crc32.Compute(buffer);
    }
}
