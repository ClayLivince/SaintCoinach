#nullable enable
using System;
using System.Buffers.Binary;
using System.IO;

namespace SaintCoinach.Inspection;

public enum KdbKind : byte
{
    Unknown,
    SyncPose,
    Source,
    SourceTranslation,
    SourceRotation,
    OtherSource,
    TargetTranslation,
    TargetScale,
    TargetRotation,
    BendRoll,
    BendStRoll,
    ExponentialMap,
    PositionConstraint,
    OrientationConstraint,
    DirectionConstraint,
    OtherTarget,
    Inverse,
    Link,
    EzParameter,
    LinearEzParameter,
    RbfInterpolation,
    Expression,
    Connection,
}

public readonly record struct KdbEndpoint(uint Hash, int Operation, uint Slot);

public sealed record KdbConnection(
    KdbEndpoint Source,
    KdbEndpoint Target,
    int Input,
    double Coefficient
);

public sealed record KdbOperation(
    uint Id,
    KdbKind Kind,
    uint Hash,
    uint FlagsA,
    uint FlagsB,
    int BodyOffset,
    KdbConnection? Link
);

public readonly record struct KdbCoordinate(uint Id, Half X, Half Y);

public sealed record KdbArray(
    ushort Type,
    int Count,
    int Offset,
    KdbOperation[] Operations,
    KdbCoordinate[] Coordinates
);

public sealed record KdbFile(
    uint Major,
    uint Minor,
    uint Revision,
    uint NameHash,
    KdbArray[] Arrays,
    ReadOnlyMemory<byte> Data
)
{
    public static KdbFile Read(ReadOnlyMemory<byte> data)
    {
        var reader = new AssetBuffer(data);
        int Relative(int field)
        {
            long p = (long)field + reader.ReadInt32(field);
            if (p < 0 || p > data.Length)
                throw new InvalidDataException("Invalid KDB relative offset");
            return (int)p;
        }
        KdbEndpoint Endpoint(int offset) =>
            new(
                reader.ReadUInt32(offset),
                reader.ReadInt32(offset + 8),
                reader.ReadUInt32(offset + 12)
            );
        KdbOperation Operation(int offset)
        {
            var kind = (KdbKind)reader.ReadByte(offset + 4);
            int body = Relative(offset + 24);
            KdbConnection? link = null;
            if (kind == KdbKind.Connection)
            {
                reader.Check(body, 56);
                link = new(
                    Endpoint(body),
                    Endpoint(body + 20),
                    reader.ReadInt32(body + 36),
                    BinaryPrimitives.ReadDoubleLittleEndian(data.Span[(body + 48)..])
                );
            }
            return new(
                reader.ReadUInt32(offset),
                kind,
                reader.ReadUInt32(offset + 8),
                reader.ReadUInt32(offset + 16),
                reader.ReadUInt32(offset + 20),
                body,
                link
            );
        }
        KdbArray Table(int offset)
        {
            ushort type = reader.ReadUInt16(offset);
            int recordOffset = Relative(offset + 4),
                count = reader.ReadInt32(recordOffset);
            if (count < 0)
                throw new InvalidDataException("Invalid KDB count");
            int start = count == 0 ? 0 : Relative(recordOffset + 4);
            return new(
                type,
                count,
                start,
                type == 0 ? reader.Rows(start, count, 28, Operation) : [],
                type == 5
                    ? reader.Rows(
                        start,
                        count,
                        8,
                        j => new KdbCoordinate(
                            reader.ReadUInt32(j),
                            BitConverter.UInt16BitsToHalf(reader.ReadUInt16(j + 4)),
                            BitConverter.UInt16BitsToHalf(reader.ReadUInt16(j + 6))
                        )
                    )
                    : []
            );
        }
        return new(
            reader.ReadUInt32(0),
            reader.ReadUInt32(4),
            reader.ReadUInt32(8),
            reader.ReadUInt32(20),
            reader.Rows(Relative(32), reader.ReadInt32(28), 8, Table),
            data
        );
    }
}
