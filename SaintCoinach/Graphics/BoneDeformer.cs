#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Numerics;
using System.Runtime.CompilerServices;
using SaintCoinach.IO;
using V4 = System.Numerics.Vector4;

namespace SaintCoinach.Graphics;

// PBD stores parent-to-child bind-space matrices indexed by bone name.
internal sealed class BoneDeformer
{
    #region Fields

    static readonly ConditionalWeakTable<PackCollection, Lazy<BoneDeformer>> cache = new();

    #endregion

    public static BoneDeformer For(PackCollection packs) =>
        cache.GetValue(packs, p => new(() => Load(p))).Value;

    readonly Dictionary<int, (int Parent, Dictionary<string, Matrix4x4> Bones)> entries = [];

    public int? Parent(int body) => entries.TryGetValue(body, out var entry) ? entry.Parent : null;

    static BoneDeformer Load(PackCollection packs)
    {
        try
        {
            if (
                packs.TryGetFile("chara/xls/bonedeformer/human.pbd", out var file)
                && file.CommonHeader.Length < (16 << 20)
            )
                return Read(file.GetData());
        }
        catch (Exception e) when (e is IOException or InvalidDataException or ArgumentException) { }
        return new();
    }

    static BoneDeformer Read(byte[] bytes)
    {
        var result = new BoneDeformer();
        var doc = Inspection.PbdFile.Read(bytes);
        foreach (var d in doc.Deformers)
        {
            int parent = doc.Nodes[d.Node].Parent;
            if (parent < 0)
                continue;
            int parentId = doc.Deformers[doc.Nodes[parent].Deformer].Id;
            var transforms = new Dictionary<string, Matrix4x4>();
            foreach (var bone in d.Bones ?? [])
            {
                var matrix = bone.Matrix;
                if (
                    !float.IsFinite(
                        matrix.M11
                            + matrix.M12
                            + matrix.M13
                            + matrix.M21
                            + matrix.M22
                            + matrix.M23
                            + matrix.M31
                            + matrix.M32
                            + matrix.M33
                            + matrix.M41
                            + matrix.M42
                            + matrix.M43
                    )
                )
                    throw new InvalidDataException("Invalid deformation");
                transforms[bone.Name] = matrix;
            }
            result.entries.Add(d.Id, (parentId, transforms));
        }
        return result;
    }

    public Matrix4x4[]? Palette(Mesh mesh, int from, int to)
    {
        if (from == to || from == 0)
            return null;
        var def = mesh.Model.Definition;
        int index = mesh.Header.BoneListIndex;
        if ((uint)index >= def.BoneLists.Length)
            return null;
        var bones = def.BoneLists[index].Bones;
        var palette = new Matrix4x4[bones.Length];
        Array.Fill(palette, Matrix4x4.Identity);
        for (int depth = 0; to != from; depth++)
        {
            if (depth >= entries.Count || !entries.TryGetValue(to, out var link))
                return null;
            for (int i = 0; i < bones.Length; i++)
                if (
                    bones[i] < def.BoneNames.Length
                    && link.Bones.TryGetValue(def.BoneNames[bones[i]], out var matrix)
                )
                    palette[i] = matrix * palette[i];
            to = link.Parent;
        }
        return palette;
    }

    // Blend once per vertex. Normals use the inverse transpose of the combined
    // linear transform, while tangent directions follow the unmodified transform.
    public static Matrix4x4 Blend(
        Matrix4x4[] palette,
        uint indices,
        V4 weights,
        uint extraIndices,
        uint extraWeights
    )
    {
        Matrix4x4 result = default;
        float sum = 0;
        for (int influence = 0; influence < (extraWeights == 0 ? 4 : 8); influence++)
        {
            int shift = (influence % 4) * 8;
            int bone = (byte)((influence < 4 ? indices : extraIndices) >> shift);
            float weight =
                influence < 4 ? weights[influence] : (byte)(extraWeights >> shift) / 255f;
            if (weight <= 0 || bone >= palette.Length)
                continue;
            result += palette[bone] * weight;
            sum += weight;
        }
        return sum > 0 ? result * (1 / sum) : Matrix4x4.Identity;
    }
}
