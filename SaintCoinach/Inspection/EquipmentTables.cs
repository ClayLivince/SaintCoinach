// Bit assignments adapted from ironworks eqp.rs (see licenses/ironworks.txt).
using System;
using System.Buffers.Binary;
using System.IO;
using System.Numerics;

namespace SaintCoinach.Inspection;

[Flags]
public enum EquipmentFlags : ulong
{
    BodyEnabled = 1UL << 0,
    BodyHideWaist = 1UL << 1,
    BodyHideThighs = 1UL << 2,
    BodyHideGlovesSmall = 1UL << 3,
    BodyHideGloveCuffs = 1UL << 4,
    BodyHideGlovesMedium = 1UL << 5,
    BodyHideGlovesLarge = 1UL << 6,
    BodyHideGorget = 1UL << 7,
    BodyShowLegs = 1UL << 8,
    BodyShowHands = 1UL << 9,
    BodyShowHead = 1UL << 10,
    BodyShowNecklace = 1UL << 11,
    BodyShowBracelets = 1UL << 12,
    BodyShowTail = 1UL << 13,
    BodyDisableBreastPhysics = 1UL << 14,
    BodyUsesVfxParameter = 1UL << 15,
    LegsEnabled = 1UL << 16,
    LegsHideKneePads = 1UL << 17,
    LegsHideBootsSmall = 1UL << 18,
    LegsHideBootsMedium = 1UL << 19,
    LegsShowFeet = 1UL << 21,
    LegsShowTail = 1UL << 22,
    HandsEnabled = 1UL << 24,
    HandsHideElbow = 1UL << 25,
    HandsHideForearm = 1UL << 26,
    HandsOverSleeve = 1UL << 27,
    HandsShowBracelets = 1UL << 28,
    HandsShowRingLeft = 1UL << 29,
    HandsShowRingRight = 1UL << 30,
    FeetEnabled = 1UL << 32,
    FeetHideKnee = 1UL << 33,
    FeetHideCalf = 1UL << 34,
    FeetHideAnkle = 1UL << 35,
    HeadEnabled = 1UL << 40,
    HeadHideScalp = 1UL << 41,
    HeadHideHair = 1UL << 42,
    HeadShowHairOverride = 1UL << 43,
    HeadHideNeck = 1UL << 44,
    HeadShowNecklace = 1UL << 45,
    HeadShowEarringsHyurRoegadyn = 1UL << 46,
    HeadShowEarringsElezenLalafell = 1UL << 47,
    HeadShowEarringsMiqoteHrothgarViera = 1UL << 48,
    HeadShowEarringsAuRa = 1UL << 49,
    HeadShowEarsHuman = 1UL << 50,
    HeadShowEarsMiqote = 1UL << 51,
    HeadShowEarsAuRa = 1UL << 52,
    HeadShowEarsViera = 1UL << 53,
    HeadDisableBangsPhysics = 1UL << 54,
    HeadDisableHairPhysics = 1UL << 55,
    HeadShowOnHrothgar = 1UL << 56,
    HeadShowOnViera = 1UL << 57,
    HeadUsesVfxParameter = 1UL << 58,
}

public readonly record struct Gimmick(
    bool Enabled,
    bool Animated,
    int RotationA,
    int RotationB,
    int RotationC,
    int UnknownA,
    int UnknownB
);

public sealed class EquipmentFile
{
    #region Fields

    private readonly ReadOnlyMemory<byte> data;

    #endregion
    #region Properties

    public ulong Control { get; }

    #endregion

    public EquipmentFile(ReadOnlyMemory<byte> bytes)
    {
        data = bytes;
        if (data.Length < 8)
            throw new InvalidDataException("Missing equipment control word");
        Control = BinaryPrimitives.ReadUInt64LittleEndian(data.Span);
    }

    private ulong Entry(int id, ulong fallback)
    {
        if (id < 0 || id >= 10240)
            return fallback;
        id = Math.Max(id, 1);
        ulong bit = 1UL << (id / 160);
        if ((Control & bit) == 0)
            return fallback;
        int offset = 8 * (160 * BitOperations.PopCount(Control & (bit - 1)) + id % 160);
        return offset > data.Length - 8
            ? fallback
            : BinaryPrimitives.ReadUInt64LittleEndian(data.Span[offset..]);
    }

    public EquipmentFlags Flags(int id) => (EquipmentFlags)Entry(id, 0x3fe00070603f00);

    public Gimmick Gimmick(int id)
    {
        ulong v = Entry(id, 0);
        int Bits(int shift, int mask) => (int)(v >> shift) & mask;
        return new(
            (v & 1) != 0,
            (v & 2) != 0,
            Bits(2, 1023),
            Bits(12, 1023),
            Bits(22, 1023),
            Bits(32, 15),
            Bits(36, 15)
        );
    }
}

public sealed class EqdpFile
{
    #region Fields

    private readonly AssetBuffer b;
    private readonly ushort[] offsets;

    #endregion
    #region Properties

    public int BlockSize { get; }
    public int Count => Math.Min(65536, BlockSize * offsets.Length);

    #endregion

    public EqdpFile(ReadOnlyMemory<byte> bytes)
    {
        b = new(bytes);
        BlockSize = b.ReadUInt16(2);
        int blockCount = b.ReadUInt16(4);
        if (BlockSize == 0 || (long)BlockSize * blockCount > int.MaxValue)
            throw new InvalidDataException("Bad EQDP size");
        offsets = b.Rows(6, blockCount, 2, b.ReadUInt16);
        foreach (int offset in offsets)
            if (offset != 65535)
                b.Check(6 + 2 * (offsets.Length + offset), 2 * BlockSize);
    }

    public ushort Entry(int id)
    {
        if (id < 0 || id >= Count || offsets[id / BlockSize] == 65535)
            return 0;
        return b.ReadUInt16(6 + 2 * (offsets.Length + offsets[id / BlockSize] + id % BlockSize));
    }

    public (bool Material, bool Model) Slot(int id, int slot)
    {
        if (slot is < 0 or > 4)
            throw new ArgumentOutOfRangeException(nameof(slot));
        int value = Entry(id) >> (2 * slot);
        return ((value & 1) != 0, (value & 2) != 0);
    }
}

public sealed record VfxParameter(ushort Set, ReadOnlyMemory<byte> Flags)
{
    public static VfxParameter[] Read(ReadOnlyMemory<byte> data) => EvpFile.Read(data).Rows;
}

public enum ShaderCellType : uint
{
    Float,
    Unsigned,
    Name,
}

public sealed record ShaderColumn(uint Id, ShaderCellType Type);

public sealed record ShaderProfile(uint Table, uint Index, uint[] Values);

public sealed record SpmFile(ShaderColumn[] Columns, ShaderProfile[] Profiles)
{
    public static SpmFile Read(ReadOnlyMemory<byte> data)
    {
        var reader = new AssetBuffer(data);
        if (reader.ReadInt32(0) != 0x01000000)
            throw new InvalidDataException("Unknown SPM version");
        var columns = reader.Rows(
            reader.ReadUInt16(6) * 4,
            reader.ReadByte(4),
            8,
            offset => new ShaderColumn(
                reader.ReadUInt32(offset),
                (ShaderCellType)reader.ReadUInt32(offset + 4)
            )
        );
        int table = reader.ReadUInt16(8) * 4;
        return new(
            columns,
            reader.Rows(
                table,
                reader.ReadByte(5),
                8,
                offset => new ShaderProfile(
                    reader.ReadUInt32(offset),
                    reader.ReadUInt32(offset + 4),
                    reader.Rows(
                        4 * reader.ReadUInt16(10) + (offset - table) / 8 * columns.Length * 4,
                        columns.Length,
                        4,
                        reader.ReadUInt32
                    )
                )
            )
        );
    }
}

public sealed record EvpFile(VfxParameter[] Rows)
{
    public static EvpFile Read(ReadOnlyMemory<byte> data) => new(ReadRows(data));

    private static VfxParameter[] ReadRows(ReadOnlyMemory<byte> data)
    {
        var reader = new AssetBuffer(data);
        if (!data.Span.StartsWith("EVP"u8))
            throw new InvalidDataException("Invalid EVP");
        int count = reader.ReadByte(3);
        return reader.Rows(
            4,
            count,
            2,
            offset => new VfxParameter(
                reader.ReadUInt16(offset),
                reader.Slice(4 + count * 2 + (offset - 4) * 256, 512).Data
            )
        );
    }
}
