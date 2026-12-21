#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Numerics;

namespace SaintCoinach.Inspection;

public readonly record struct SkeletonOverride(ushort Race, ushort Set, ushort Skeleton);

public sealed class EstFile
{
    #region Fields

    readonly AssetBuffer b;

    #endregion
    #region Properties

    public int Count { get; }

    #endregion

    public EstFile(ReadOnlyMemory<byte> data)
    {
        b = new(data);
        Count = b.ReadInt32(0);
        if (Count < 0 || Count > (data.Length - 4) / 6)
            throw new InvalidDataException("Invalid EST size");
    }

    public ushort? Find(ushort race, ushort set)
    {
        uint key = ((uint)race << 16) | set;
        int a = 0,
            z = Count;
        while (a < z)
        {
            int mid = a + (z - a) / 2;
            uint value = b.ReadUInt32(4 + 4 * mid);
            if (value == key)
                return b.ReadUInt16(4 + 4 * Count + 2 * mid);
            if (value < key)
                a = mid + 1;
            else
                z = mid;
        }
        return null;
    }

    public IEnumerable<SkeletonOverride> Entries()
    {
        for (int j = 0; j < Count; j++)
            yield return new(
                b.ReadUInt16(6 + j * 4),
                b.ReadUInt16(4 + j * 4),
                b.ReadUInt16(4 + 4 * Count + j * 2)
            );
    }
}

public sealed record DeformerNode(short Parent, short Child, short Sibling, ushort Deformer);

public sealed record BoneTransform(string Name, Matrix4x4 Matrix);

public sealed record PreBoneDeformer(ushort Id, ushort Node, float Scale, BoneTransform[]? Bones);

public sealed record PbdFile(PreBoneDeformer[] Deformers, DeformerNode[] Nodes)
{
    public static PbdFile Read(ReadOnlyMemory<byte> data)
    {
        var reader = new AssetBuffer(data);
        int count = reader.ReadInt32(0);
        if (count < 0 || count > 65536 || count > (data.Length - 4) / 20)
            throw new InvalidDataException("Invalid PBD size");
        var nodes = reader.Rows(
            4 + count * 12,
            count,
            8,
            recordOffset => new DeformerNode(
                reader.ReadInt16(recordOffset),
                reader.ReadInt16(recordOffset + 2),
                reader.ReadInt16(recordOffset + 4),
                reader.ReadUInt16(recordOffset + 6)
            )
        );
        foreach (var node in nodes)
            if (
                node.Parent >= count
                || node.Child >= count
                || node.Sibling >= count
                || node.Deformer >= count
            )
                throw new InvalidDataException("Invalid PBD reference");
        return new(
            reader.Rows(
                4,
                count,
                12,
                recordOffset =>
                {
                    if (reader.ReadUInt16(recordOffset + 2) >= count)
                        throw new InvalidDataException("Invalid PBD node");
                    int offset = reader.ReadInt32(recordOffset + 4);
                    BoneTransform[]? bones = null;
                    if (offset > 0)
                    {
                        int n = reader.ReadInt32(offset);
                        if (n < 0 || n > 65536)
                            throw new InvalidDataException("Invalid PBD bone count");
                        int start = checked(offset + 4 + n * 2 + 3) & ~3;
                        bones = reader.Rows(
                            start,
                            n,
                            48,
                            r =>
                            {
                                int name = reader.ReadInt16(offset + 4 + (r - start) / 24);
                                if (name < 0)
                                    throw new InvalidDataException("Invalid PBD bone name");
                                float ReadMatrixElement(int k) => reader.ReadSingle(r + k * 4);
                                // Store the three packed rows as columns for System.Numerics.
                                return new BoneTransform(
                                    reader.Text(offset + name),
                                    new Matrix4x4(
                                        ReadMatrixElement(0),
                                        ReadMatrixElement(4),
                                        ReadMatrixElement(8),
                                        0,
                                        ReadMatrixElement(1),
                                        ReadMatrixElement(5),
                                        ReadMatrixElement(9),
                                        0,
                                        ReadMatrixElement(2),
                                        ReadMatrixElement(6),
                                        ReadMatrixElement(10),
                                        0,
                                        ReadMatrixElement(3),
                                        ReadMatrixElement(7),
                                        ReadMatrixElement(11),
                                        1
                                    )
                                );
                            }
                        );
                    }
                    return new PreBoneDeformer(
                        reader.ReadUInt16(recordOffset),
                        reader.ReadUInt16(recordOffset + 2),
                        reader.ReadSingle(recordOffset + 8),
                        bones
                    );
                }
            ),
            nodes
        );
    }
}
