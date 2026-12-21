using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace SaintCoinach.Graphics;

public sealed class ImcFile
{
    #region Properties

    public ushort VariantCount { get; }
    public ushort PartMask { get; }
    public IReadOnlyList<ImcVariant> Entries { get; }
    public IReadOnlyList<ImcPart> Parts { get; }
    public int TrailingBytes { get; }
    public bool MatchesHeader =>
        TrailingBytes == 0
        && Entries.Count
            == (VariantCount + 1) * System.Numerics.BitOperations.PopCount((uint)PartMask);

    #endregion

    public ImcFile(ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length < 4)
            throw new InvalidDataException("Truncated IMC header");
        VariantCount = BinaryPrimitives.ReadUInt16LittleEndian(bytes);
        PartMask = BinaryPrimitives.ReadUInt16LittleEndian(bytes[2..]);
        var parts = new List<ImcPart>();
        for (byte bit = 0; bit < 16; bit++)
            if ((PartMask & (1 << bit)) != 0)
                parts.Add(new ImcPart(bit));

        // A partial final row must not invalidate the preceding complete entries.
        var entries = new ImcVariant[(bytes.Length - 4) / 6];
        TrailingBytes = (bytes.Length - 4) % 6;
        for (int j = 0; j < entries.Length; j++)
        {
            var row = bytes.Slice(4 + 6 * j, 6);
            entries[j] = new ImcVariant
            {
                MaterialId = row[0],
                DecalId = row[1],
                PartVisibilityMask = BinaryPrimitives.ReadUInt16LittleEndian(row[2..]),
                VfxId = row[4],
                MaterialAnimationFlags = row[5],
            };
            if (parts.Count != 0)
                parts[j % parts.Count]._Variants.Add(entries[j]);
        }
        Parts = parts.Where(part => part._Variants.Count != 0).ToArray();
        Entries = Array.AsReadOnly(entries);
    }

    public ImcVariant? Entry(int part, int variant)
    {
        if ((uint)part >= 16 || (PartMask & (1 << part)) == 0)
            return null;
        int slot = System.Numerics.BitOperations.PopCount((uint)(PartMask & ((1 << part) - 1)));
        if (slot >= Parts.Count)
            return null;
        var variants = Parts[slot].Variants;
        return (uint)variant < variants.Count ? variants[variant] : null;
    }

    public IO.File SourceFile { get; }
    public short PartsMask => unchecked((short)PartMask);
    public short Count => unchecked((short)VariantCount);

    public ImcFile(IO.File sourceFile)
        : this(sourceFile.GetData()) => SourceFile = sourceFile;

    public static ImcFile Read(ReadOnlySpan<byte> data) => new(data);

    public ImcVariant GetVariant(int index) => GetVariant(Parts.First().Bit, index);

    public ImcVariant GetVariant(byte partKey, int index) =>
        Entry(partKey, index)
        ?? throw new ArgumentOutOfRangeException(
            nameof(index),
            $"No IMC entry at part {partKey}, variant {index}"
        );
}
