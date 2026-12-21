#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using SaintCoinach.Inspection;
using NumericsVector = System.Numerics.Vector3;

namespace SaintCoinach.Graphics.Pcb;

public readonly record struct CollisionEntry(uint Id, NumericsVector Min, NumericsVector Max)
{
    public string FileName => $"tr{Id:D4}.pcb";
}

public readonly record struct CollisionFace(byte A, byte B, byte C, byte Flags, ulong Material);

public sealed record CollisionNode(
    int Offset,
    int[] Children,
    NumericsVector Min,
    NumericsVector Max,
    NumericsVector[] Vertices,
    CollisionFace[] Faces
);

public sealed record CollisionFile(
    uint Version,
    NumericsVector Min,
    NumericsVector Max,
    CollisionEntry[]? Entries,
    CollisionNode[] Nodes,
    bool Wide
)
{
    public static CollisionFile Read(ReadOnlyMemory<byte> data, bool? wide = null)
    {
        var reader = new AssetBuffer(data);
        if (reader.ReadInt32(0) != 0 || reader.Length == 32)
            return new(
                0,
                reader.ReadVector3(4),
                reader.ReadVector3(16),
                reader.Rows(
                    32,
                    reader.ReadInt32(0),
                    32,
                    offset => new CollisionEntry(
                        reader.ReadUInt32(offset),
                        reader.ReadVector3(offset + 4),
                        reader.ReadVector3(offset + 16)
                    )
                ),
                [],
                false
            );
        if (reader.ReadUInt32(4) is not (0 or 1 or 4))
            throw new InvalidDataException("Unknown PCB mesh version");
        // Version zero (w1f2) places the face count after the packed
        // vertex count and a reserved halfword. Its faces are six bytes.
        bool legacy = reader.ReadUInt32(4) == 0;
        int FaceCount(int offset) => reader.ReadUInt16(offset + (legacy ? 44 : 42));
        int RawCount(int offset) => legacy ? 0 : reader.ReadUInt16(offset + 44);
        var work = new Stack<int>();
        var children = new Dictionary<int, int[]>();
        work.Push(16);
        while (work.TryPop(out int offset))
        {
            reader.Check(offset, 48);
            if (children.Count > reader.ReadUInt32(8) || children.ContainsKey(offset))
                throw new InvalidDataException("Invalid PCB tree");
            var links = new List<int>(2);
            for (int j = 8; j <= 12; j += 4)
            {
                int delta = reader.ReadInt32(offset + j);
                if (delta == 0)
                    continue;
                if (delta < 48 || delta > reader.Length - offset)
                    throw new InvalidDataException("Invalid PCB child offset");
                work.Push(offset + delta);
                links.Add(offset + delta);
            }
            children.Add(offset, links.ToArray());
        }
        var starts = children.Keys.Order().ToArray();
        int End(int i) => i + 1 < starts.Length ? starts[i + 1] : reader.Length;
        int Faces(int offset) =>
            offset + 48 + 12 * RawCount(offset) + 6 * reader.ReadUInt16(offset + 40);
        // Some narrow meshes pad their nodes to wide strides. A blank wide
        // primitive in that padding is evidence for the narrow encoding.
        bool FitsWide(int i)
        {
            int offset = starts[i],
                recordOffset = Faces(offset),
                count = FaceCount(offset);
            if (recordOffset > End(i) - count * 12)
                return false;
            for (int j = 0; j < count; j++)
                if (!data.Span.Slice(recordOffset + j * 12, 12).ContainsAnyExcept((byte)0))
                    return false;
            return true;
        }
        bool isWide = wide ?? (!legacy && Enumerable.Range(0, starts.Length).All(FitsWide));
        int stride = isWide ? 12 : 6;
        var nodes = starts
            .Select(
                (offset, i) =>
                {
                    int recordOffset = Faces(offset),
                        count = FaceCount(offset);
                    if (recordOffset > End(i) - count * stride)
                        throw new InvalidDataException("Overlapping PCB nodes");
                    var min = reader.ReadVector3(offset + 16);
                    var max = reader.ReadVector3(offset + 28);
                    var scale = (max - min) / 65535f;
                    var raw = reader.Rows(offset + 48, RawCount(offset), 12, reader.ReadVector3);
                    var packed = reader.Rows(
                        offset + 48 + 12 * raw.Length,
                        reader.ReadUInt16(offset + 40),
                        6,
                        r =>
                            min
                            + scale
                                * new NumericsVector(
                                    reader.ReadUInt16(r),
                                    reader.ReadUInt16(r + 2),
                                    reader.ReadUInt16(r + 4)
                                )
                    );
                    var faces = reader.Rows(
                        recordOffset,
                        count,
                        stride,
                        r => new CollisionFace(
                            reader.ReadByte(r),
                            reader.ReadByte(r + 1),
                            reader.ReadByte(r + 2),
                            reader.ReadByte(r + 3),
                            isWide
                                ? reader.ReadUInt32(r + 4) | ((ulong)reader.ReadUInt32(r + 8) << 32)
                                : reader.ReadUInt16(r + 4)
                        )
                    );
                    int vertexCount = raw.Length + packed.Length;
                    if (
                        faces.Any(f =>
                            f.A >= vertexCount || f.B >= vertexCount || f.C >= vertexCount
                        )
                    )
                        throw new InvalidDataException($"PCB index outside node at {offset:X}");
                    return new CollisionNode(
                        offset,
                        children[offset],
                        min,
                        max,
                        [.. raw, .. packed],
                        faces
                    );
                }
            )
            .ToArray();
        return new(reader.ReadUInt32(4), nodes[0].Min, nodes[0].Max, null, nodes, isWide);
    }
}
