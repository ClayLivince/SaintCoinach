#nullable enable
// FPEB and WAOE layouts based on XIViewer (see licenses/XIViewer.txt).
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace SaintCoinach.Inspection;

internal sealed class FlatTables
{
    #region Fields

    private readonly AssetBuffer b;

    #endregion
    #region Properties

    internal int Root { get; }

    #endregion

    internal FlatTables(ReadOnlyMemory<byte> bytes, string identifier)
    {
        b = new(bytes);
        if (b.Tag(4) != identifier)
            throw new InvalidDataException("Unexpected FlatBuffer identifier");
        Root = b.Check(b.ReadInt32(0), 4);
    }

    internal int Field(int table, int index, int width = 4)
    {
        int meta = checked(table - b.ReadInt32(table));
        int length = b.ReadUInt16(meta),
            size = b.ReadUInt16(meta + 2);
        if (length < 4 || size < 4)
            throw new InvalidDataException("Invalid FlatBuffer table");
        b.Check(meta, length);
        b.Check(table, size);
        int offset = 4 + index * 2;
        if (offset + 2 > length)
            return 0;
        int field = b.ReadUInt16(meta + offset);
        if (field == 0)
            return 0;
        if (field < 4 || field > size - width)
            throw new InvalidDataException("Invalid FlatBuffer field");
        return table + field;
    }

    internal uint Id(int table)
    {
        int offset = Field(table, 0);
        return offset == 0 ? 0 : b.ReadUInt32(offset);
    }

    internal int[] Vector(int table, int index)
    {
        int offset = Field(table, index);
        if (offset == 0)
            return [];
        int at = checked(offset + b.ReadInt32(offset));
        return b.Rows(
            at + 4,
            b.ReadInt32(at),
            4,
            recordOffset =>
            {
                int row = b.Check(checked(recordOffset + b.ReadInt32(recordOffset)), 4);
                if (row <= recordOffset)
                    throw new InvalidDataException("Invalid FlatBuffer vector reference");
                return row;
            }
        );
    }

    internal (int Index, int Offset)[] Slots(int table)
    {
        int v = checked(table - b.ReadInt32(table));
        return b.Rows(
            v + 4,
            (b.ReadUInt16(v) - 4) / 2,
            2,
            offset =>
            {
                int index = (offset - v - 4) / 2;
                return (index, Field(table, index, 1));
            }
        );
    }
}

public readonly record struct FacialParameter(
    uint Model,
    uint Face,
    uint Shape,
    uint BoneHash,
    float Scale
)
{
    private static uint Hash(string name)
    {
        uint hash = 2166136261;
        foreach (byte c in Encoding.ASCII.GetBytes(name))
            hash = unchecked((hash ^ c) * 16777619);
        return hash;
    }

    #region Fields

    private static readonly uint Left = Hash("j_f_noanim_eyesize_l"),
        Right = Hash("j_f_noanim_eyesize_r");

    #endregion
    #region Properties

    public string? Bone =>
        BoneHash == Left ? "j_f_noanim_eyesize_l"
        : BoneHash == Right ? "j_f_noanim_eyesize_r"
        : null;

    #endregion

    public static FacialParameter[] Read(ReadOnlyMemory<byte> bytes) => FpebFile.Read(bytes).Rows;
}

public readonly record struct AttachOffset(ushort Id)
{
    #region Properties

    public bool DemiHuman => Id >= 10000;
    public string FileName => DemiHuman ? $"d{Id - 10000:D4}.atch" : $"m{Id:D4}.atch";

    #endregion

    public static AttachOffset[] Read(ReadOnlyMemory<byte> data) => WaoeFile.Read(data).Rows;
}

public readonly record struct WeaponType(uint Set, string Code)
{
    public static WeaponType[] Read(ReadOnlyMemory<byte> data) => WtdFile.Read(data).Rows;

    public static string? Lookup(ReadOnlySpan<WeaponType> types, uint set)
    {
        if (types.IsEmpty)
            return null;
        int lo = 0,
            hi = types.Length;
        while (lo < hi)
        {
            int mid = lo + (hi - lo) / 2;
            if (types[mid].Set <= set)
                lo = mid + 1;
            else
                hi = mid;
        }
        return types[Math.Max(0, lo - 1)].Code;
    }
}

public sealed record FpebFile(FacialParameter[] Rows)
{
    public static FpebFile Read(ReadOnlyMemory<byte> data) => new(ReadRows(data));

    private static FacialParameter[] ReadRows(ReadOnlyMemory<byte> bytes)
    {
        var t = new FlatTables(bytes, "FPEB");
        var reader = new AssetBuffer(bytes);
        var result = new List<FacialParameter>();
        foreach (int model in t.Vector(t.Root, 2))
        foreach (int face in t.Vector(model, 2))
        foreach (int group in t.Vector(face, 2))
        foreach (int shape in t.Vector(group, 1))
        foreach (int param in t.Vector(shape, 1))
        {
            int offset = t.Field(param, 3);
            result.Add(
                new(
                    t.Id(model),
                    t.Id(face),
                    t.Id(shape),
                    t.Id(param),
                    offset == 0 ? 1 : reader.ReadSingle(offset)
                )
            );
        }
        return result.ToArray();
    }
}

public sealed record WaoeFile(AttachOffset[] Rows)
{
    public static WaoeFile Read(ReadOnlyMemory<byte> data) => new(ReadRows(data));

    private static AttachOffset[] ReadRows(ReadOnlyMemory<byte> data)
    {
        var reader = new AssetBuffer(data);
        return reader.Rows(
            2,
            reader.ReadUInt16(0),
            2,
            offset => new AttachOffset(reader.ReadUInt16(offset))
        );
    }
}

public sealed record WtdFile(WeaponType[] Rows)
{
    public static WtdFile Read(ReadOnlyMemory<byte> data) => new(ReadRows(data));

    private static WeaponType[] ReadRows(ReadOnlyMemory<byte> data)
    {
        var reader = new AssetBuffer(data);
        return reader.Rows(
            4,
            reader.ReadUInt16(2),
            8,
            offset => new WeaponType(
                reader.ReadUInt32(offset),
                new string([
                    (char)reader.ReadByte(offset + 6),
                    (char)reader.ReadByte(offset + 5),
                    (char)reader.ReadByte(offset + 4),
                ])
            )
        );
    }
}
