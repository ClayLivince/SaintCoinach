#nullable enable
namespace SaintCoinach.Graphics.Scene;

using Vector3 = System.Numerics.Vector3;

public sealed partial class Scene
{
    internal void AddRider(MeshData[] parts)
    {
        var posed = new Scene();
        foreach (var part in parts)
        {
            foreach (var point in part.Positions)
            {
                posed.min = Vector3.Min(posed.min, point);
                posed.max = Vector3.Max(posed.max, point);
            }
            posed.Parts.Add(part);
            posed.Triangles += part.Indices.Length / 3;
        }
        Merge(posed);
    }
}
