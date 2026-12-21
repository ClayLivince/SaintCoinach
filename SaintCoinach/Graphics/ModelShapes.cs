using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace SaintCoinach.Graphics;

public readonly record struct ModelRange(ushort Offset, ushort Count);

public sealed record ExtraLod(
    ModelRange LightShaft,
    ModelRange Glass,
    ModelRange MaterialChange,
    ModelRange CrestChange,
    ushort[] Reserved
);

public readonly record struct NeckMorph(
    System.Numerics.Vector3 Position,
    uint Weights,
    System.Numerics.Vector3 Normal,
    uint BoneIndices
);

public readonly record struct FaceVertex(System.Numerics.Vector3 Position, uint Unknown);

public readonly record struct ShapeValue(ushort Index, ushort Vertex);

public sealed record ShapeMesh(uint StartIndex, ReadOnlyMemory<ShapeValue> Values);

public sealed record ModelShape(string Name, ReadOnlyMemory<ShapeMesh>[] Levels)
{
    public IEnumerable<ShapeValue> Replacements(ModelQuality quality, int startIndex)
    {
        if ((uint)quality >= Levels.Length)
            throw new ArgumentOutOfRangeException(nameof(quality));
        foreach (var mesh in Levels[(int)quality].ToArray())
            if (mesh.StartIndex == startIndex)
                foreach (var value in mesh.Values.ToArray())
                    yield return value;
    }

    // A shape rewrites index positions, not vertex numbers. Never mutate the cached base mesh.
    public ushort[] Apply(Mesh mesh)
    {
        var result = (ushort[])mesh.Indices.Clone();
        foreach (var value in Replacements(mesh.Model.Quality, mesh.Header.IndexBufferOffset))
        {
            if (value.Index >= result.Length || value.Vertex >= mesh.Vertices.Length)
                throw new InvalidDataException("MDL shape replacement out of range");
            result[value.Index] = value.Vertex;
        }
        return result;
    }

    internal static ModelShape[] Read(ModelDefinition model, ReadOnlyMemory<byte> names)
    {
        var strings = new Inspection.AssetBuffer(names);
        var values = model
            .ShapeReplacements.Select(v => new ShapeValue(v.Index, v.Vertex))
            .ToArray();
        var meshes = model
            .ShapeMeshHeaders.Select(m =>
            {
                uint start = m.ValueOffset,
                    count = m.ValueCount;
                if ((long)start + count > values.Length)
                    throw new InvalidDataException("Invalid shape values");
                return new ShapeMesh(m.MeshStartIndex, values.AsMemory((int)start, (int)count));
            })
            .ToArray();
        return model
            .ShapeHeaders.Select(shape =>
            {
                var ranges = new ReadOnlyMemory<ShapeMesh>[3];
                ushort[] start = [shape.StartLod0, shape.StartLod1, shape.StartLod2];
                ushort[] count = [shape.CountLod0, shape.CountLod1, shape.CountLod2];
                for (int j = 0; j < 3; j++)
                {
                    if (count[j] == 0)
                        continue;
                    if (start[j] + count[j] > meshes.Length)
                        throw new InvalidDataException("Invalid shape mesh range");
                    ranges[j] = meshes.AsMemory(start[j], count[j]);
                }
                return new ModelShape(strings.Text((int)shape.NameOffset), ranges);
            })
            .ToArray();
    }
}
