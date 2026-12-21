#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;

namespace SaintCoinach.Inspection;

public sealed record BindPoint(int Id, string Bone, Vector3 Position, Vector3 Rotation);

public sealed record EidFile(short Version1, short Version2, uint Unknown, BindPoint[] Points)
{
    public bool Radians => Version1 == 0x3132;

    public static EidFile Read(ReadOnlyMemory<byte> data)
    {
        var reader = new AssetBuffer(data);
        if (reader.Tag(0) != "die\0")
            throw new InvalidDataException("Invalid EID header");
        short version = reader.ReadInt16(4);
        int count = reader.ReadInt32(8);
        bool modern = version == 0x3132;
        int stride = modern ? 64 : 44;
        if (16L + count * (long)stride != data.Length)
            throw new InvalidDataException("Incorrect EID length");
        return new(
            version,
            reader.ReadInt16(6),
            reader.ReadUInt32(12),
            reader.Rows(
                16,
                count,
                stride,
                offset =>
                {
                    int recordOffset = modern ? offset + 32 : offset;
                    return new BindPoint(
                        reader.ReadInt32(recordOffset),
                        reader.FixedText(modern ? offset : offset + 28, modern ? 32 : 12),
                        reader.ReadVector3(recordOffset + 4),
                        reader.ReadVector3(recordOffset + 16)
                    );
                }
            )
        );
    }
}

public sealed record AttachmentState(string Bone, float Scale, Vector3 Offset, Vector3 Rotation);

public sealed record AttachmentPoint(string Tag, bool Accessory, AttachmentState[] States);

public sealed record AtchFile(ushort StateCount, AttachmentPoint[] Points)
{
    public static AtchFile Read(ReadOnlyMemory<byte> data)
    {
        var reader = new AssetBuffer(data);
        int n = reader.ReadUInt16(0),
            flags = 4 + 4 * n;
        ushort count = reader.ReadUInt16(2);
        reader.Check(flags, 32);
        if ((long)n * count * 32 > data.Length - flags - 32)
            throw new InvalidDataException("Invalid ATCH states");
        return new(
            count,
            reader.Rows(
                4,
                n,
                4,
                offset =>
                {
                    int row = (offset - 4) / 4;
                    bool accessory =
                        row < 256 && (reader.ReadByte(flags + row / 8) & (1 << (row % 8))) != 0;
                    return new AttachmentPoint(
                        new string(reader.FixedText(offset, 4).Reverse().ToArray()),
                        accessory,
                        reader.Rows(
                            flags + 32 + row * count * 32,
                            count,
                            32,
                            recordOffset => new AttachmentState(
                                reader.Text(reader.ReadInt32(recordOffset)),
                                reader.ReadSingle(recordOffset + 4),
                                reader.ReadVector3(recordOffset + 8),
                                reader.ReadVector3(recordOffset + 20)
                            )
                        )
                    );
                }
            )
        );
    }
}

public sealed record AnimationLayer(uint Id, short[] Bones)
{
    public static AnimationLayer[] Read(ReadOnlyMemory<byte> data, int offset = 0)
    {
        var reader = new AssetBuffer(data);
        if (reader.Tag(offset) != "hpla")
            throw new InvalidDataException("Invalid animation layer header");
        return reader.Rows(
            offset + 6,
            reader.ReadUInt16(offset + 4),
            2,
            p =>
            {
                int recordOffset = checked(offset + reader.ReadUInt16(p));
                return new AnimationLayer(
                    reader.ReadUInt32(recordOffset),
                    reader.Rows(
                        recordOffset + 6,
                        reader.ReadUInt16(recordOffset + 4),
                        2,
                        reader.ReadInt16
                    )
                );
            }
        );
    }
}

public sealed record SkeletonData(
    string Version,
    uint Character,
    uint[] Mappers,
    short[] LodBoneCounts,
    short[] ConnectBones,
    AnimationLayer[] Layers,
    ReadOnlyMemory<byte> Havok
)
{
    public SkeletonRig ReadRig()
    {
        if (
            System.Runtime.InteropServices.MemoryMarshal.TryGetArray(Havok, out var view)
            && view.Array != null
        )
            return new HavokFile(view.Array, view.Offset, view.Offset + view.Count).Rig();
        return new HavokFile(Havok.ToArray(), 0, Havok.Length).Rig();
    }

    public static SkeletonData Read(ReadOnlyMemory<byte> data)
    {
        var reader = new AssetBuffer(data);
        string tag = reader.Tag(4);
        if (reader.Tag(0) != "blks" || tag is not ("0011" or "0111" or "0021" or "0031" or "1031"))
            throw new InvalidDataException("Invalid SKLB version");
        bool wide = tag is "0031" or "1031";
        int layers = wide ? reader.ReadInt32(8) : reader.ReadUInt16(8),
            payload = wide ? reader.ReadInt32(12) : reader.ReadUInt16(10);
        var header = reader.Slice(0, payload);
        return new(
            new string(tag.Reverse().ToArray()),
            header.ReadUInt32(wide ? 20 : 12),
            header.Rows(wide ? 24 : 16, 4, 4, header.ReadUInt32),
            wide ? [] : header.Rows(32, 3, 2, header.ReadInt16),
            tag == "0031"
                ? [header.ReadInt16(16)]
                : header.Rows(wide ? 40 : 38, 4, 2, header.ReadInt16),
            AnimationLayer.Read(header.Data, layers),
            data[payload..]
        );
    }
}

[Flags]
public enum SkeletonSections : uint
{
    Animation = 1,
    LookAt = 2,
    Ccd = 4,
    Feet = 8,
    Slope = 16,
}

public sealed record LookAtParameter(
    Vector4 Angles,
    Vector3 Forward,
    float Limit,
    Vector3 Eye,
    uint Flags,
    float Gain,
    byte Index
);

public sealed record LookAtElement(byte Priority, byte Parameter, string Bone, string Parent);

public sealed record LookAtGroup(string Name, LookAtElement[] Elements);

public sealed record SkeletonSlope(
    int UnknownA,
    int UnknownB,
    uint UnknownC,
    Vector2 Angles,
    Vector3[] Points
);

public sealed record SkpFile(
    string Version,
    SkeletonSections Sections,
    uint CcdOffset,
    uint FootOffset,
    AnimationLayer[] Layers,
    LookAtParameter[] Parameters,
    LookAtGroup[] Groups,
    SkeletonSlope? Slope
)
{
    public static SkpFile Read(ReadOnlyMemory<byte> data)
    {
        var reader = new AssetBuffer(data);
        int header = reader.ReadInt32(12);
        reader.Check(0, header);
        if (reader.Tag(0) != "plks" || header < 28)
            throw new InvalidDataException("Invalid SKP header");
        var flags = (SkeletonSections)reader.ReadUInt32(8);
        LookAtParameter[] parameters = [];
        var groups = new List<LookAtGroup>();
        if (flags.HasFlag(SkeletonSections.LookAt))
        {
            int offset = reader.ReadInt32(16),
                count = reader.ReadByte(offset),
                n = reader.ReadByte(offset + 1),
                start = offset + 2 + n;
            parameters = reader.Rows(
                start,
                count,
                56,
                recordOffset => new LookAtParameter(
                    new(reader.ReadVector3(recordOffset), reader.ReadSingle(recordOffset + 12)),
                    reader.ReadVector3(recordOffset + 16),
                    reader.ReadSingle(recordOffset + 28),
                    reader.ReadVector3(recordOffset + 32),
                    reader.ReadUInt32(recordOffset + 44),
                    reader.ReadSingle(recordOffset + 48),
                    reader.ReadByte(recordOffset + 52)
                )
            );
            int cursor = start + count * 56;
            for (int j = 0; j < n; j++)
            {
                int elements = reader.ReadByte(cursor + 32);
                groups.Add(
                    new(
                        reader.FixedText(cursor, 32),
                        reader.Rows(
                            cursor + 33,
                            elements,
                            66,
                            recordOffset => new LookAtElement(
                                reader.ReadByte(recordOffset),
                                reader.ReadByte(recordOffset + 1),
                                reader.FixedText(recordOffset + 2, 32),
                                reader.FixedText(recordOffset + 34, 32)
                            )
                        )
                    )
                );
                cursor += 33 + elements * 66;
            }
        }
        SkeletonSlope? slope = null;
        if (flags.HasFlag(SkeletonSections.Slope) && header >= 32 && reader.ReadInt32(28) != 0)
        {
            int offset = reader.ReadInt32(28);
            if (reader.Tag(offset) != "psf\0" || reader.ReadUInt32(offset + 4) != 0x02000000)
                throw new InvalidDataException("Invalid SKP slope");
            slope = new(
                reader.ReadInt32(offset + 8),
                reader.ReadInt32(offset + 12),
                reader.ReadUInt32(offset + 16),
                new(reader.ReadSingle(offset + 20), reader.ReadSingle(offset + 24)),
                reader.Rows(offset + 32, reader.ReadInt32(offset + 28), 12, reader.ReadVector3)
            );
        }
        return new(
            new string(reader.Tag(4).Reverse().ToArray()),
            flags,
            reader.ReadUInt32(20),
            reader.ReadUInt32(24),
            flags.HasFlag(SkeletonSections.Animation) ? AnimationLayer.Read(data, header) : [],
            parameters,
            groups.ToArray(),
            slope
        );
    }
}
