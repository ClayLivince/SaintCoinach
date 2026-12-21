#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Threading;
using SaintCoinach.Imaging;
using SaintCoinach.Inspection;

namespace SaintCoinach.Graphics.Scene;

using SaintCoinach.Graphics.Preview;
using Vector2 = System.Numerics.Vector2;
using Vector3 = System.Numerics.Vector3;

public sealed partial class Scene
{
    #region Fields

    string grassRoot = "";

    #endregion
    #region Properties

    public GzdFile? Grass { get; private set; }

    #endregion

    void LoadGrass(Territory area)
    {
        grassRoot = area.BasePath + "grass/";
        try
        {
            if (area.Packs.TryGetFile(grassRoot + "grass_zone_data.gzd", out var file))
                Grass = GzdFile.Read(file.GetData());
        }
        catch (Exception ex) when (ex is System.IO.InvalidDataException or System.IO.IOException)
        {
            missing.Add(grassRoot + ex.Message);
        }
    }

    public sealed partial class DetailView
    {
        #region Fields

        readonly Dictionary<GrassCell, MeshData[]> patches = [];
        readonly Dictionary<int, StudioMaterial?> blades = [];
        readonly Dictionary<string, MeshData[]> shrubs = [];

        #endregion
        #region Properties

        public int GrassMeshes => patches.Values.Sum(p => p.Length);

        #endregion

        void UpdateGrass(Vector3 eye, CancellationToken token, bool wait, bool slicedGrass)
        {
            if (source.Grass is not { } zone || source.worldPacks == null)
                return;
            var cells = zone
                .Cells.Select(c => (cell: c, d: Vector3.Distance(eye, c.Center) - c.Radius))
                .Where(x => x.d <= 45)
                .OrderBy(x => x.d)
                .ThenBy(x => x.cell.Detail)
                .DistinctBy(x => (x.cell.X, x.cell.Y, x.cell.Z))
                .Take(8)
                .Select(x => x.cell)
                .ToArray();
            foreach (var old in patches.Keys.Except(cells).ToArray())
                patches.Remove(old);
            foreach (var cell in cells)
            {
                token.ThrowIfCancellationRequested();
                if (patches.ContainsKey(cell))
                    continue;
                if (wait)
                {
                    Pending = true;
                    break;
                }
                try
                {
                    patches[cell] = source.worldPacks.TryGetFile(
                        source.grassRoot + cell.FileName,
                        out var file
                    )
                        ? Plant(GgdFile.Read(file.GetData()), zone, token).ToArray()
                        : [];
                }
                catch (Exception e)
                    when (e is not (OperationCanceledException or OutOfMemoryException))
                {
                    System.Diagnostics.Debug.WriteLine(e.Message);
                    patches[cell] = [];
                }
                wait = slicedGrass;
            }
        }

        StudioMaterial? Blade(int slot, GzdFile zone, CancellationToken token)
        {
            if (blades.TryGetValue(slot, out var cached))
                return cached;
            if (slot >= zone.Colors.Length || zone.Colors[slot].Length == 0)
                return null;
            var path = source.grassRoot + zone.Colors[slot] + ".tex";
            return blades[slot] =
                source.worldPacks!.TryGetFile(path, out var file) && file is ImageFile image
                    ? new(
                        path,
                        "grass.shpk",
                        TextureDecoder.MaterialMap(image, 1024, token),
                        null,
                        false
                    )
                    : null;
        }

        IEnumerable<MeshData> Plant(GgdFile grid, GzdFile zone, CancellationToken token)
        {
            int faces = 0,
                remaining = 100000;
            foreach (var chunk in grid.Chunks)
            {
                int at = 0;
                foreach (var (slot, count) in chunk.Counts.Index())
                {
                    token.ThrowIfCancellationRequested();
                    int first = at;
                    at += count;
                    if (count == 0)
                        continue;
                    if (slot < 3)
                    {
                        if (Blade(slot, zone, token) is not { } surface)
                            continue;
                        for (int start = first; start < at && remaining > 0; start += 16000)
                        {
                            int n = Math.Min(remaining, Math.Min(16000, at - start));
                            remaining -= n;
                            var positions = new Vector3[n * 4];
                            var normals = new Vector3[n * 4];
                            var uv = new Vector2[n * 4];
                            var indices = new ushort[n * 6];
                            for (int j = 0; j < n; j++)
                            {
                                var p = chunk.Placements[start + j];
                                var foot = grid.Origin + p.Position;
                                var across =
                                    Vector3.Transform(Vector3.UnitX, p.Rotation)
                                    * (.5f * p.ScaleXZ);
                                var up = Vector3.Transform(Vector3.UnitY, p.Rotation) * p.ScaleY;
                                int k = j * 4;
                                positions[k] = foot - across + up;
                                positions[k + 1] = foot + across + up;
                                positions[k + 2] = foot - across;
                                positions[k + 3] = foot + across;
                                float u = (p.Profile % 8) / 8f;
                                uv[k] = new(u, 1);
                                uv[k + 1] = new(u + .125f, 1);
                                uv[k + 2] = new(u, 0);
                                uv[k + 3] = new(u + .125f, 0);
                                Array.Fill(normals, Vector3.UnitY, k, 4);
                                indices[6 * j] = (ushort)k;
                                indices[6 * j + 1] = (ushort)(k + 1);
                                indices[6 * j + 2] = (ushort)(k + 2);
                                indices[6 * j + 3] = (ushort)(k + 2);
                                indices[6 * j + 4] = (ushort)(k + 1);
                                indices[6 * j + 5] = (ushort)(k + 3);
                            }
                            yield return new(positions, normals, uv, indices, surface);
                        }
                        continue;
                    }
                    if (slot - 3 >= zone.Models.Length || faces >= 40000)
                        continue;
                    var path = zone.Models[slot - 3];
                    if (!shrubs.TryGetValue(path, out var model))
                    {
                        var scene = new Scene { territory = true };
                        if (
                            path.Length != 0
                            && source.worldPacks!.TryGetFile(path, out var file)
                            && file is ModelFile mdl
                        )
                            scene.Add(mdl.GetModelDefinition(), Matrix4x4.Identity, token, true);
                        shrubs[path] = model = scene.Parts.ToArray();
                    }
                    for (int i = first; i < at && faces < 40000; i++)
                    {
                        var p = chunk.Placements[i];
                        var transform =
                            Matrix4x4.CreateScale(p.ScaleXZ, p.ScaleY, p.ScaleXZ)
                            * Matrix4x4.CreateFromQuaternion(p.Rotation)
                            * Matrix4x4.CreateTranslation(grid.Origin + p.Position);
                        foreach (var mesh in model)
                        {
                            faces += mesh.Indices.Length / 3;
                            yield return mesh with
                            {
                                Positions = mesh
                                    .Positions.Select(v => Vector3.Transform(v, transform))
                                    .ToArray(),
                                Normals = mesh
                                    .Normals.Select(v => Vector3.Transform(v, p.Rotation))
                                    .ToArray(),
                            };
                        }
                    }
                }
            }
        }
    }
}
