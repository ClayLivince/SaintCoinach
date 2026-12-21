#nullable enable
using System;
using System.Buffers.Binary;
using System.IO;
using System.Text;

namespace SaintCoinach.Inspection;

public readonly record struct FontGlyph(
    Rune Character,
    ushort ShiftJis,
    ushort TextureIndex,
    ushort X,
    ushort Y,
    byte Width,
    byte Height,
    sbyte NextOffsetX,
    sbyte OffsetY
)
{
    #region Properties

    public int TextureFile => TextureIndex / 4;
    public int Channel => TextureIndex % 4;
    public int AdvanceWidth => Width + NextOffsetX;

    #endregion
}

public readonly record struct KerningPair(
    Rune Left,
    Rune Right,
    ushort LeftShiftJis,
    ushort RightShiftJis,
    int Offset
);

public sealed record FdtFile(
    ushort Width,
    ushort Height,
    float Size,
    int LineHeight,
    int Ascent,
    FontGlyph[] Glyphs,
    KerningPair[] Kerning
)
{
    #region Properties

    public int Descent => LineHeight - Ascent;

    #endregion

    // Preserve duplicate glyphs (notably spaces) in file order.
    public FontGlyph? Glyph(Rune c)
    {
        int index = Array.FindIndex(Glyphs, g => g.Character == c);
        return index < 0 ? null : Glyphs[index];
    }

    public int KerningBetween(Rune left, Rune right) =>
        Array.Find(Kerning, pair => pair.Left == left && pair.Right == right).Offset;

    public static FdtFile Read(ReadOnlyMemory<byte> bytes)
    {
        var reader = new AssetBuffer(bytes);
        if (reader.Tag(0) != "fcsv")
            throw new InvalidDataException("Invalid FDT header");
        int offset = reader.Check(reader.ReadInt32(8), 32),
            k = reader.Check(reader.ReadInt32(12), 16);
        if (offset < 16 || k < 16 || reader.Tag(offset) != "fthd" || reader.Tag(k) != "knhd")
            throw new InvalidDataException("Invalid FDT tables");
        Rune Character(int recordOffset)
        {
            Span<byte> packed = stackalloc byte[4];
            BinaryPrimitives.WriteUInt32BigEndian(packed, reader.ReadUInt32(recordOffset));
            Rune.DecodeFromUtf8(packed.TrimStart((byte)0), out var value, out _);
            return value;
        }
        return new(
            reader.ReadUInt16(offset + 16),
            reader.ReadUInt16(offset + 18),
            reader.ReadSingle(offset + 20),
            reader.ReadInt32(offset + 24),
            reader.ReadInt32(offset + 28),
            reader.Rows(
                offset + 32,
                reader.ReadInt32(offset + 4),
                16,
                recordOffset => new FontGlyph(
                    Character(recordOffset),
                    reader.ReadUInt16(recordOffset + 4),
                    reader.ReadUInt16(recordOffset + 6),
                    reader.ReadUInt16(recordOffset + 8),
                    reader.ReadUInt16(recordOffset + 10),
                    reader.ReadByte(recordOffset + 12),
                    reader.ReadByte(recordOffset + 13),
                    (sbyte)reader.ReadByte(recordOffset + 14),
                    (sbyte)reader.ReadByte(recordOffset + 15)
                )
            ),
            reader.Rows(
                k + 16,
                reader.ReadInt32(k + 4),
                16,
                recordOffset => new KerningPair(
                    Character(recordOffset),
                    Character(recordOffset + 4),
                    reader.ReadUInt16(recordOffset + 8),
                    reader.ReadUInt16(recordOffset + 10),
                    reader.ReadInt32(recordOffset + 12)
                )
            )
        );
    }
}
