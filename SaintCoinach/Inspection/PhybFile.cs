#nullable enable
using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Numerics;

namespace SaintCoinach.Inspection;

[Flags]
public enum SimulationFlags : byte
{
    Simulating = 1,
    Collisions = 2,
    Continuous = 4,
    GroundPlane = 8,
    FixedLength = 16,
}

public enum PhysicsCollisionType
{
    Both,
    Outside,
    Inside,
}

public enum PhysicsChainType : uint
{
    Sphere,
    Capsule,
}

public abstract record CollisionShape(string Name, string Bone);

public sealed record PhysicsCapsule(
    string Name,
    string Bone,
    string EndBone,
    Vector3 Start,
    Vector3 End,
    float Radius
) : CollisionShape(Name, Bone);

public sealed record PhysicsEllipsoid(string Name, string Bone, Vector3[] Offsets, float Radius)
    : CollisionShape(Name, Bone);

public sealed record PhysicsPlane(
    string Name,
    string Bone,
    Vector3 Offset,
    Vector3 Normal,
    float Thickness
) : CollisionShape(Name, Bone);

public sealed record PhysicsTriangle(
    string Name,
    string Bone,
    Vector4[] UnknownA,
    Vector3 Offset,
    Vector3 UnknownB,
    Vector3 UnknownC,
    float Thickness
) : CollisionShape(Name, Bone);

public sealed record PhysicsSphere(string Name, string Bone, Vector3 Offset, float Thickness)
    : CollisionShape(Name, Bone);

public sealed record PhysicsCollision(string Name, PhysicsCollisionType Type);

public sealed record PhysicsNode(
    string Bone,
    float Radius,
    float AttractByAnimation,
    float Wind,
    float Gravity,
    float ConeAngle,
    Vector3 ConeAxis,
    Vector3 PlaneNormal,
    uint CollisionFlags,
    uint ContinuousFlags
);

public sealed record PhysicsChain(
    float Damping,
    float MaxSpeed,
    float Friction,
    float CollisionDamping,
    float Repulsion,
    Vector3 LastBoneOffset,
    PhysicsChainType Type,
    PhysicsCollision[] Collisions,
    PhysicsNode[] Nodes
);

public readonly record struct ChainPoint(ushort Chain, ushort Node);

public sealed record PhysicsConnector(
    ChainPoint Start,
    ChainPoint End,
    float Radius,
    float Friction,
    float Damping,
    float Repulsion,
    uint CollisionFlags,
    uint ContinuousFlags
);

public sealed record PhysicsPin(string Bone, Vector3 Offset, ChainPoint Point, float? Stiffness);

public sealed record PhysicsSpring(ChainPoint Start, ChainPoint End, float Stretch, float Compress);

public sealed record PostAlignment(string Collision, ChainPoint Point);

public sealed record PhysicsSimulator(
    Vector3 Gravity,
    Vector3 Wind,
    ushort ConstraintLoops,
    ushort CollisionLoops,
    SimulationFlags Flags,
    byte Group,
    PhysicsCollision[] Objects,
    PhysicsCollision[] Links,
    PhysicsChain[] Chains,
    PhysicsConnector[] Connectors,
    PhysicsPin[] Attractors,
    PhysicsPin[] Pins,
    PhysicsSpring[] Springs,
    PostAlignment[] Alignments
);

public sealed record PhybFile(
    int Version,
    uint? DataType,
    CollisionShape[] Shapes,
    PhysicsSimulator[] Simulators,
    ReadOnlyMemory<byte>? Extended
)
{
    public static PhybFile Read(ReadOnlyMemory<byte> data)
    {
        var file = new AssetBuffer(data);
        int end = data.Length,
            footer = end - 24;
        ReadOnlyMemory<byte>? extended = null;
        if (footer >= 0 && file.Tag(footer) == "PACK" && file.ReadUInt16(footer + 6) > 0)
        {
            long size = BinaryPrimitives.ReadInt64LittleEndian(data.Span[(footer + 16)..]);
            long delta = BinaryPrimitives.ReadInt64LittleEndian(data.Span[(footer + 8)..]);
            if (
                size >= 40
                && size <= end
                && delta >= 24 - size
                && delta <= -16
                && file.Tag(footer + (int)delta) == "EPHB"
            )
            {
                end -= (int)size;
                extended = data.Slice(footer + (int)delta + 16, -(int)delta - 16);
            }
        }
        var reader = file.Slice(0, end);
        int version = reader.ReadInt32(0),
            p = version > 0 ? 8 : 4;
        int shape = reader.ReadInt32(p),
            sim = reader.ReadInt32(p + 4);
        if (shape < 0 || sim < 0)
            throw new InvalidDataException("Invalid PHYB section offset");
        var shapes = new List<CollisionShape>();
        string Name(int recordOffset) => reader.FixedText(recordOffset, 32);
        if (shape != sim)
        {
            int cursor = shape + 8;
            void Group(int index, int stride, Func<int, string, string, CollisionShape> read)
            {
                int count = reader.ReadByte(shape + index);
                shapes.AddRange(
                    reader.Rows(
                        cursor,
                        count,
                        stride,
                        recordOffset =>
                            read(recordOffset, Name(recordOffset), Name(recordOffset + 32))
                    )
                );
                cursor += count * stride;
            }
            Group(
                0,
                124,
                (recordOffset, n, a) =>
                    new PhysicsCapsule(
                        n,
                        a,
                        Name(recordOffset + 64),
                        reader.ReadVector3(recordOffset + 96),
                        reader.ReadVector3(recordOffset + 108),
                        reader.ReadSingle(recordOffset + 120)
                    )
            );
            Group(
                1,
                116,
                (recordOffset, n, a) =>
                    new PhysicsEllipsoid(
                        n,
                        a,
                        reader.Rows(recordOffset + 64, 4, 12, reader.ReadVector3),
                        reader.ReadSingle(recordOffset + 112)
                    )
            );
            Group(
                2,
                92,
                (recordOffset, n, a) =>
                    new PhysicsPlane(
                        n,
                        a,
                        reader.ReadVector3(recordOffset + 64),
                        reader.ReadVector3(recordOffset + 76),
                        reader.ReadSingle(recordOffset + 88)
                    )
            );
            Group(
                3,
                168,
                (recordOffset, n, a) =>
                    new PhysicsTriangle(
                        n,
                        a,
                        reader.Rows(
                            recordOffset + 64,
                            4,
                            16,
                            r => new Vector4(reader.ReadVector3(r), reader.ReadSingle(r + 12))
                        ),
                        reader.ReadVector3(recordOffset + 128),
                        reader.ReadVector3(recordOffset + 140),
                        reader.ReadVector3(recordOffset + 152),
                        reader.ReadSingle(recordOffset + 164)
                    )
            );
            Group(
                4,
                80,
                (recordOffset, n, a) =>
                    new PhysicsSphere(
                        n,
                        a,
                        reader.ReadVector3(recordOffset + 64),
                        reader.ReadSingle(recordOffset + 76)
                    )
            );
        }
        // All simulator and chain tables use the position after the simulator count as their base.
        T[] Table<T>(int offsetField, int count, int stride, Func<int, T> read)
        {
            if (count == 0)
                return [];
            int offset = reader.ReadInt32(offsetField);
            if (offset < 0 || offset > end - sim - 4)
                throw new InvalidDataException("Invalid PHYB table offset");
            return reader.Rows(sim + 4 + offset, count, stride, read);
        }
        PhysicsCollision Collision(int recordOffset) =>
            new(Name(recordOffset), (PhysicsCollisionType)reader.ReadInt32(recordOffset + 32));
        PhysicsNode Node(int recordOffset) =>
            new(
                Name(recordOffset),
                reader.ReadSingle(recordOffset + 32),
                reader.ReadSingle(recordOffset + 36),
                reader.ReadSingle(recordOffset + 40),
                reader.ReadSingle(recordOffset + 44),
                reader.ReadSingle(recordOffset + 48),
                reader.ReadVector3(recordOffset + 52),
                reader.ReadVector3(recordOffset + 64),
                reader.ReadUInt32(recordOffset + 76),
                reader.ReadUInt32(recordOffset + 80)
            );
        PhysicsChain Chain(int recordOffset) =>
            new(
                reader.ReadSingle(recordOffset + 4),
                reader.ReadSingle(recordOffset + 8),
                reader.ReadSingle(recordOffset + 12),
                reader.ReadSingle(recordOffset + 16),
                reader.ReadSingle(recordOffset + 20),
                reader.ReadVector3(recordOffset + 24),
                (PhysicsChainType)reader.ReadUInt32(recordOffset + 36),
                Table(recordOffset + 40, reader.ReadUInt16(recordOffset), 36, Collision),
                Table(recordOffset + 44, reader.ReadUInt16(recordOffset + 2), 84, Node)
            );
        ChainPoint Pair(int recordOffset) =>
            new(reader.ReadUInt16(recordOffset), reader.ReadUInt16(recordOffset + 4));
        PhysicsPin Pin(int recordOffset, bool attract) =>
            new(
                Name(recordOffset),
                reader.ReadVector3(recordOffset + 32),
                new(reader.ReadUInt16(recordOffset + 44), reader.ReadUInt16(recordOffset + 46)),
                attract ? reader.ReadSingle(recordOffset + 48) : null
            );
        PhysicsSimulator Simulator(int recordOffset)
        {
            T[] Rows<T>(int index, int stride, Func<int, T> read) =>
                Table(
                    recordOffset + 40 + 4 * index,
                    reader.ReadByte(recordOffset + index),
                    stride,
                    read
                );
            return new(
                reader.ReadVector3(recordOffset + 8),
                reader.ReadVector3(recordOffset + 20),
                reader.ReadUInt16(recordOffset + 32),
                reader.ReadUInt16(recordOffset + 34),
                (SimulationFlags)reader.ReadByte(recordOffset + 36),
                reader.ReadByte(recordOffset + 37),
                Rows(0, 36, Collision),
                Rows(1, 36, Collision),
                Rows(2, 48, Chain),
                Rows(
                    3,
                    32,
                    r => new PhysicsConnector(
                        Pair(r),
                        Pair(r + 2),
                        reader.ReadSingle(r + 8),
                        reader.ReadSingle(r + 12),
                        reader.ReadSingle(r + 16),
                        reader.ReadSingle(r + 20),
                        reader.ReadUInt32(r + 24),
                        reader.ReadUInt32(r + 28)
                    )
                ),
                Rows(4, 52, r => Pin(r, true)),
                Rows(5, 48, r => Pin(r, false)),
                Rows(
                    6,
                    16,
                    r => new PhysicsSpring(
                        Pair(r),
                        Pair(r + 2),
                        reader.ReadSingle(r + 8),
                        reader.ReadSingle(r + 12)
                    )
                ),
                Rows(
                    7,
                    36,
                    r => new PostAlignment(
                        Name(r),
                        new(reader.ReadUInt16(r + 32), reader.ReadUInt16(r + 34))
                    )
                )
            );
        }
        return new(
            version,
            version > 0 ? reader.ReadUInt32(4) : null,
            shapes.ToArray(),
            sim >= end ? [] : reader.Rows(sim + 4, reader.ReadInt32(sim), 72, Simulator),
            extended
        );
    }
}
