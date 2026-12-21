#nullable enable
using System;
using System.Buffers.Binary;
using System.IO;
using System.Numerics;
using System.Text;

namespace SaintCoinach.Inspection;

// Offsets are local to a view. Nested records share the expansion budget.
internal sealed class AssetBuffer
{
    #region Fields

    // Nested references can revisit a range. Limit total expansion as well as each individual read.
    private const int MaxRecordCount = 3_000_000;
    private const int BaseExpansionBytes = 65_536;
    private const int ExpansionFactor = 12;

    #endregion

    private sealed class Budget(long remaining)
    {
        public void Charge(int bytes)
        {
            if ((remaining -= bytes) < 0)
                throw new InvalidDataException("Excessive repeated asset references");
        }
    }

    private readonly Budget budget;

    #region Properties

    public ReadOnlyMemory<byte> Data { get; }
    public int Length => Data.Length;

    #endregion

    public AssetBuffer(ReadOnlyMemory<byte> data)
        : this(data, new Budget(BaseExpansionBytes + (long)data.Length * ExpansionFactor)) { }

    private AssetBuffer(ReadOnlyMemory<byte> data, Budget budget) =>
        (Data, this.budget) = (data, budget);

    public int Check(int offset, int length)
    {
        if (offset < 0 || length < 0 || length > Length - offset)
            throw new InvalidDataException($"Region {offset:X}+{length:X} exceeds {Length:X}");
        return offset;
    }

    public AssetBuffer Slice(int offset, int length) =>
        new(Data.Slice(Check(offset, length), length), budget);

    public byte ReadByte(int offset) => Data.Span[Check(offset, 1)];

    public ushort ReadUInt16(int offset) =>
        BinaryPrimitives.ReadUInt16LittleEndian(Data.Span[Check(offset, 2)..]);

    public short ReadInt16(int offset) =>
        BinaryPrimitives.ReadInt16LittleEndian(Data.Span[Check(offset, 2)..]);

    public int ReadInt32(int offset) =>
        BinaryPrimitives.ReadInt32LittleEndian(Data.Span[Check(offset, 4)..]);

    public uint ReadUInt32(int offset) =>
        BinaryPrimitives.ReadUInt32LittleEndian(Data.Span[Check(offset, 4)..]);

    public float ReadSingle(int offset) =>
        BinaryPrimitives.ReadSingleLittleEndian(Data.Span[Check(offset, 4)..]);

    public Vector3 ReadVector3(int offset) =>
        new(ReadSingle(offset), ReadSingle(offset + 4), ReadSingle(offset + 8));

    public string Tag(int offset) => Encoding.ASCII.GetString(Data.Span.Slice(Check(offset, 4), 4));

    // Legacy files can pad both before a section and inside its header.
    internal (int Section, int Body) LayerSection()
    {
        Check(0, 12);
        bool isLayerGroup = Tag(0) switch
        {
            "LGB1" => true,
            "SGB1" or "LVB1" => false,
            _ => throw new InvalidDataException("Unknown layer container"),
        };
        int sectionOffset = Data.Span[12..].IndexOf(isLayerGroup ? "LGP1"u8 : "SCN1"u8);
        if (sectionOffset < 0)
            throw new InvalidDataException("Missing layer section");
        sectionOffset += 12;
        Check(sectionOffset, 16);
        if (!isLayerGroup)
            return (
                sectionOffset,
                Check(
                    sectionOffset
                        + (
                            ReadInt32(sectionOffset + 8) == 0 && ReadInt32(sectionOffset + 12) == 0
                                ? 16
                                : 8
                        ),
                    28
                )
            );
        int sectionSize = ReadInt32(sectionOffset + 4);
        if (sectionSize < 24)
            throw new InvalidDataException("Invalid LGP1 section size");
        Check(sectionOffset, sectionSize);
        return (sectionOffset, sectionOffset + sectionSize - 16);
    }

    public string FixedText(int offset, int length)
    {
        var bytes = Data.Span.Slice(Check(offset, length), length);
        int end = bytes.IndexOf((byte)0);
        return Encoding.UTF8.GetString(end < 0 ? bytes : bytes[..end]);
    }

    public string Text(int offset)
    {
        var rest = Data.Span[Check(offset, 1)..];
        int length = rest.IndexOf((byte)0);
        if (length < 0)
            throw new InvalidDataException("Unterminated asset string");
        budget.Charge(length + 1);
        return Encoding.UTF8.GetString(rest[..length]);
    }

    public T[] Rows<T>(int offset, int count, int stride, Func<int, T> readRecord)
    {
        if (stride <= 0 || count < 0 || count > MaxRecordCount || count > Length / stride)
            throw new InvalidDataException($"Invalid count {count} at {offset:X}");
        Check(offset, count * stride);
        budget.Charge(count * stride);
        var records = new T[count];
        for (int i = 0; i < count; i++)
            records[i] = readRecord(offset + i * stride);
        return records;
    }
}
