#nullable enable
using System;
using System.Linq;
using System.Numerics;
using G = SaintCoinach.Graphics;

namespace SaintCoinach.Graphics.Scene;

using Vector3 = System.Numerics.Vector3;
using Vector4 = System.Numerics.Vector4;

internal sealed class SceneRig(
    string[] names,
    int[] parents,
    Matrix4x4[] bindWorld,
    Matrix4x4[] world,
    float height
)
{
    #region Properties
    public string[] Names { get; } = names;
    public int[] Parents { get; } = parents;
    public Matrix4x4[] BindWorld { get; } = bindWorld.ToArray();
    public Matrix4x4[] World { get; } = world;
    public float Height { get; } = height;
    #endregion
}

internal sealed record MeshSkin(
    SceneRig Rig,
    Vector3[] Positions,
    Vector3[] Normals,
    int Width,
    int WeightedVertices,
    (int Bone, float Weight)[] Links
)
{
    public static MeshSkin? Bind(SceneRig rig, G.Mesh mesh, MeshData part, bool animated)
    {
        int table = mesh.Header.BoneListIndex;
        var def = mesh.Model.Definition;
        if ((uint)table >= def.BoneLists.Length)
            return null;
        int Bone(ushort i)
        {
            if (i >= def.BoneNames.Length)
                return -1;
            string name = def.BoneNames[i];
            int index = Array.IndexOf(rig.Names, name);
            // A base SKLB has no auxiliary facial and hairstyle bones.
            if (index < 0 && (name.StartsWith("j_f_") || name.StartsWith("j_ex_h")))
                index = Array.IndexOf(rig.Names, "j_kao");
            return index;
        }
        int[] palette = def.BoneLists[table].Bones.Select(Bone).ToArray();
        int width = mesh.VertexFormat.Elements.Any(x => x.DataType == G.VertexDataType.Byte8)
            ? 8
            : 4;
        var links = new (int Bone, float Weight)[part.Positions.Length * width];
        int weightedVertices = 0;
        for (int i = 0; i < part.Positions.Length; i++)
        {
            var vertex = mesh.Vertices[i];

            if (vertex.BlendIndices is not uint ids || vertex.BlendWeights is not { } weights)
                continue;
            var w = new Vector4(weights.X, weights.Y, weights.Z, weights.W);
            float sum = 0;
            int used = 0;
            for (int j = 0; j < width; j++)
            {
                int id = (byte)((j < 4 ? ids : vertex.ExtraBlendIndices) >> (8 * (j % 4)));
                float weight =
                    j < 4 ? w[j] : (byte)(vertex.ExtraBlendWeights >> (8 * (j - 4))) / 255f;
                if (
                    !float.IsFinite(weight)
                    || weight <= 0
                    || id >= palette.Length
                    || palette[id] < 0
                )
                    continue;
                // Missing auxiliary bones may have been mapped to the same face joint.
                // A glTF vertex must reference each nonzero joint at most once.
                int first = i * width;
                int target = 0;
                while (target < used && links[first + target].Bone != palette[id])
                    target++;
                if (target == used)
                    used++;
                links[first + target] = (palette[id], links[first + target].Weight + weight);
                sum += weight;
            }
            if (sum > 0)
            {
                weightedVertices++;
                for (int j = 0; j < used; j++)
                    links[i * width + j].Weight /= sum;
            }
        }

        if (weightedVertices == 0)
            return null;
        return new(
            rig,
            animated ? part.Positions.ToArray() : part.Positions,
            animated ? part.Normals.ToArray() : part.Normals,
            width,
            weightedVertices,
            links
        );
    }

    public static MeshSkin? Attach(SceneRig rig, MeshData part, string joint)
    {
        int bone = Array.IndexOf(rig.Names, joint);
        if (bone < 0)
            return null;
        return new(
            rig,
            part.Positions,
            part.Normals,
            4,
            part.Positions.Length,
            Enumerable
                .Range(0, part.Positions.Length * 4)
                .Select(index => (bone, index % 4 == 0 ? 1f : 0f))
                .ToArray()
        );
    }
}
