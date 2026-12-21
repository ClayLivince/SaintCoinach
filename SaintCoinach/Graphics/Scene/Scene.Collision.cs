#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using SaintCoinach.Graphics.Pcb;

namespace SaintCoinach.Graphics.Scene;

using SaintCoinach.Graphics.Preview;
using Vector2 = System.Numerics.Vector2;
using Vector3 = System.Numerics.Vector3;

public sealed partial class Scene
{
    #region Fields

    string collisionRoot = "";
    CollisionEntry[] tiles = [];

    #endregion
    #region Properties

    public int CollisionTiles => tiles.Length;

    #endregion
    bool showCollision;

    void LoadCollision(Territory area)
    {
        collisionRoot = area.BasePath + "collision/";
        var list = collisionRoot + "list.pcb";
        try
        {
            if (area.Packs.TryGetFile(list, out var file))
                tiles = CollisionFile.Read(file.GetData()).Entries ?? [];
        }
        catch (Exception ex) when (ex is System.IO.InvalidDataException or System.IO.IOException)
        {
            missing.Add(list);
        }
    }

    static StudioMaterial Swatch(byte id, bool overlay)
    {
        int rgb = id switch
        {
            1 => 0x976506,
            2 => 0x86c152,
            3 => 0xf7b946,
            4 => 0x8d8d59,
            5 => 0xff66ff,
            6 => 0xff0000,
            7 => 0xdadac4,
            8 => 0x436524,
            9 => 0xfbe3b5,
            10 => 0x7030a0,
            11 => 0xc6d9f0,
            12 => 0x548dd4,
            13 => 0x1f497d,
            14 => 0xffff00,
            _ => 0xb8bdc7,
        };
        return new StudioMaterial(
            "collision/" + id,
            "bgnolighting.shpk",
            new(
                1,
                1,
                [(byte)rgb, (byte)(rgb >> 8), (byte)(rgb >> 16), overlay ? (byte)130 : (byte)255]
            ),
            null,
            overlay
        )
        {
            CastsShadow = false,
        };
    }

    static IEnumerable<MeshData> PhysicsMeshes(
        CollisionFile doc,
        bool overlay,
        CancellationToken ct
    )
    {
        var groups = new Dictionary<byte, List<Vector3>>();
        int budget = overlay ? 24000 : MaxTriangles;
        foreach (var node in doc.Nodes)
        {
            ct.ThrowIfCancellationRequested();
            foreach (var f in node.Faces)
            {
                byte id = (byte)(f.Material & 255);
                if (id > 14)
                    id = 0;
                if (!groups.TryGetValue(id, out var vertices))
                    groups[id] = vertices = [];
                vertices.Add(node.Vertices[f.A]);
                vertices.Add(node.Vertices[f.B]);
                vertices.Add(node.Vertices[f.C]);
                if (--budget == 0)
                    break;
            }
            if (budget == 0)
                break;
        }
        foreach (var (id, vertices) in groups)
        {
            var material = Swatch(id, overlay);
            foreach (var points in vertices.Chunk(60000))
            {
                ct.ThrowIfCancellationRequested();
                var normals = new Vector3[points.Length];
                var indices = new ushort[points.Length];
                for (int i = 0; i < points.Length; i += 3)
                {
                    var n = Vector3.Cross(points[i + 1] - points[i], points[i + 2] - points[i]);
                    n = n.LengthSquared() > 1e-12f ? Vector3.Normalize(n) : Vector3.UnitY;
                    for (int j = i; j < i + 3; j++)
                    {
                        normals[j] = n;
                        indices[j] = (ushort)j;
                        if (overlay)
                            points[j] += n * (n.Y < 0 ? -.035f : .035f);
                    }
                }
                yield return new(points, normals, new Vector2[points.Length], indices, material);
            }
        }
    }

    public static Scene? FromCollision(ReadOnlyMemory<byte> bytes, CancellationToken ct)
    {
        var doc = CollisionFile.Read(bytes);
        if (doc.Entries != null)
            return null;
        var scene = new Scene();
        foreach (var mesh in PhysicsMeshes(doc, false, ct))
        {
            scene.Parts.Add(mesh);
            foreach (var p in mesh.Positions)
            {
                scene.min = Vector3.Min(scene.min, p);
                scene.max = Vector3.Max(scene.max, p);
            }
            scene.Triangles += mesh.Indices.Length / 3;
        }
        scene.Limited = doc.Nodes.Sum(n => (long)n.Faces.Length) > scene.Triangles;
        return scene.Parts.Count == 0 ? null : scene;
    }

    public sealed partial class DetailView
    {
        readonly Dictionary<uint, MeshData[]> collision = [];
        public int CollisionMeshes => collision.Values.Sum(m => m.Length);

        void UpdateCollision(Vector3 eye, CancellationToken ct, bool sliced)
        {
            if (!source.showCollision || source.worldPacks == null)
                return;
            var near = source
                .tiles.Select(t =>
                    (tile: t, d: Vector3.DistanceSquared(eye, Vector3.Clamp(eye, t.Min, t.Max)))
                )
                .Where(x => x.d <= 65 * 65)
                .OrderBy(x => x.d)
                .Take(12)
                .Select(x => x.tile)
                .ToArray();
            foreach (var key in collision.Keys.Except(near.Select(t => t.Id)).ToArray())
                collision.Remove(key);
            bool loaded = false;
            foreach (var tile in near)
            {
                ct.ThrowIfCancellationRequested();
                if (collision.ContainsKey(tile.Id))
                    continue;
                if (sliced && loaded)
                {
                    Pending = true;
                    break;
                }
                var path = source.collisionRoot + tile.FileName;
                try
                {
                    collision[tile.Id] = source.worldPacks.TryGetFile(path, out var file)
                        ? PhysicsMeshes(CollisionFile.Read(file.GetData()), true, ct).ToArray()
                        : [];
                }
                catch (Exception ex)
                    when (ex is System.IO.InvalidDataException or System.IO.IOException)
                {
                    Trace?.Invoke(path + " " + ex.Message);
                    collision[tile.Id] = [];
                }
                loaded = true;
            }
        }
    }
}
