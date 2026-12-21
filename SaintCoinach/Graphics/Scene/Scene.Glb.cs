#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Text.Json;
using System.Threading;
using SaintCoinach.Imaging;

namespace SaintCoinach.Graphics.Scene;

using SaintCoinach.Graphics.Preview;
using Vector2 = System.Numerics.Vector2;
using Vector3 = System.Numerics.Vector3;

public sealed partial class Scene
{
    // The host supplies a PNG encoder so the runtime stays independent of the UI toolkit.
    public void ExportGlb(string path, Action<Pixels, Stream> encode, CancellationToken ct)
    {
        var temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using var bin = new FileStream(
                temp + ".bin",
                FileMode.CreateNew,
                FileAccess.ReadWrite,
                FileShare.None,
                65536,
                FileOptions.DeleteOnClose
            );
            using var data = new BinaryWriter(bin);
            var views = new List<object>();
            var accessors = new List<object>();
            var images = new List<object>();
            var textures = new List<object>();
            var materials = new List<object>();
            var lookup = new Dictionary<StudioMaterial, int>();
            var nodes = new List<object>();
            var roots = new List<int>();
            var skins = new List<object>();
            var meshes = new List<object>();
            void Align()
            {
                while (bin.Position % 4 != 0)
                    data.Write((byte)0);
            }
            int View(Action write)
            {
                Align();
                long offset = bin.Position;
                write();
                views.Add(
                    new
                    {
                        buffer = 0,
                        byteOffset = offset,
                        byteLength = bin.Position - offset,
                    }
                );
                return views.Count - 1;
            }
            int Attribute(
                int count,
                string type,
                Action write,
                float[]? min = null,
                float[]? max = null,
                bool joints = false
            )
            {
                int bufferView = View(write);
                accessors.Add(
                    new
                    {
                        bufferView,
                        componentType = joints || type == "SCALAR" ? 5123 : 5126,
                        count,
                        type,
                        min,
                        max,
                    }
                );
                return accessors.Count - 1;
            }
            object Texture(Pixels pixels)
            {
                ct.ThrowIfCancellationRequested();
                // Encoders may seek back to the start of their stream.
                using var png = new MemoryStream();
                encode(pixels, png);
                images.Add(
                    new { bufferView = View(() => png.WriteTo(bin)), mimeType = "image/png" }
                );
                textures.Add(new { source = images.Count - 1 });
                return new { index = textures.Count - 1 };
            }
            int? Material(StudioMaterial? surface)
            {
                if (surface == null)
                    return null;
                if (lookup.TryGetValue(surface, out int id))
                    return id;
                object? normalTexture = null,
                    metallicRoughnessTexture = null;
                if (surface.Detail is { } detail)
                {
                    var normal = new byte[detail.Bgra.Length];
                    var pbr = new byte[normal.Length];
                    var metal = surface.Reflectance;
                    for (int i = 0; i < normal.Length; i += 4)
                    {
                        float x = detail.Bgra[i + 2] / 127.5f - 1,
                            y = detail.Bgra[i + 1] / 127.5f - 1;
                        normal[i] = (byte)(
                            127.5f * (1 + MathF.Sqrt(Math.Max(0, 1 - x * x - y * y)))
                        );
                        normal[i + 1] = detail.Bgra[i + 1];
                        normal[i + 2] = detail.Bgra[i + 2];
                        normal[i + 3] = 255;
                        pbr[i] =
                            metal != null
                            && metal.Width == detail.Width
                            && metal.Height == detail.Height
                                ? metal.Bgra[i + 3]
                                : (byte)0;
                        pbr[i + 1] = detail.Bgra[i];
                        pbr[i + 2] = pbr[i + 3] = 255;
                    }
                    normalTexture = Texture(new(detail.Width, detail.Height, normal));
                    metallicRoughnessTexture = Texture(new(detail.Width, detail.Height, pbr));
                }
                bool mask =
                    !surface.Blend
                    && Enumerable
                        .Range(0, surface.Color.Width * surface.Color.Height)
                        .Any(i => surface.Color.Bgra[i * 4 + 3] < 255 * surface.DepthCutoff);
                materials.Add(
                    new
                    {
                        name = surface.Path,
                        doubleSided = true,
                        alphaMode = surface.Blend ? "BLEND"
                        : mask ? "MASK"
                        : "OPAQUE",
                        alphaCutoff = mask ? (float?)surface.DepthCutoff : null,
                        normalTexture,
                        occlusionTexture = surface.AmbientOcclusion is { } occlusion
                            ? Texture(occlusion)
                            : null,
                        pbrMetallicRoughness = new
                        {
                            baseColorTexture = Texture(surface.Color),
                            metallicRoughnessTexture,
                            metallicFactor = metallicRoughnessTexture == null ? 0 : 1,
                            roughnessFactor = metallicRoughnessTexture == null ? .75f : 1f,
                        },
                    }
                );
                return lookup[surface] = materials.Count - 1;
            }
            void WriteMatrix(Matrix4x4 matrix)
            {
                // System.Numerics uses row vectors. glTF stores the transposed transform
                // in column-major order, so the serialized float sequence is identical.
                for (int row = 0; row < 4; row++)
                for (int column = 0; column < 4; column++)
                    data.Write(matrix[row, column]);
            }

            int AddSkin(SceneRig rig)
            {
                var pose = rig.World.ToArray();
                int first = nodes.Count;
                int root = first + pose.Length;
                var children = Enumerable
                    .Range(0, pose.Length)
                    .ToLookup(bone => rig.Parents[bone], bone => first + bone);
                for (int bone = 0; bone < pose.Length; bone++)
                {
                    int parent = rig.Parents[bone];
                    var local = pose[bone];
                    if (parent >= 0)
                    {
                        if (!Matrix4x4.Invert(pose[parent], out var inverse))
                            throw new InvalidDataException(
                                "Singular joint transform: " + rig.Names[parent]
                            );
                        local *= inverse;
                    }
                    local.Translation *= rig.Height;
                    if (
                        !Matrix4x4.Decompose(
                            local,
                            out var scale,
                            out var orientation,
                            out var translation
                        )
                    )
                        throw new InvalidDataException(
                            "Invalid local transform: " + rig.Names[bone]
                        );
                    orientation = Quaternion.Normalize(orientation);
                    nodes.Add(
                        new
                        {
                            name = rig.Names[bone],
                            children = children.Contains(bone) ? children[bone].ToArray() : null,
                            translation = new[] { translation.X, translation.Y, translation.Z },
                            rotation = new[]
                            {
                                orientation.X,
                                orientation.Y,
                                orientation.Z,
                                orientation.W,
                            },
                            scale = new[] { scale.X, scale.Y, scale.Z },
                        }
                    );
                }
                // Unweighted vertices remain fixed in model space on the identity root.
                nodes.Add(
                    new
                    {
                        name = "Skeleton",
                        children = Enumerable
                            .Range(0, pose.Length)
                            .Where(b => rig.Parents[b] < 0)
                            .Select(b => first + b)
                            .ToArray(),
                    }
                );
                roots.Add(root);
                int inverseBindMatrices = Attribute(
                    pose.Length + 1,
                    "MAT4",
                    () =>
                    {
                        foreach (var transform in rig.BindWorld)
                        {
                            var bind = transform;
                            bind.Translation *= rig.Height;
                            if (!Matrix4x4.Invert(bind, out var inverse))
                                throw new InvalidDataException("Singular bind pose.");
                            WriteMatrix(inverse);
                        }
                        WriteMatrix(Matrix4x4.Identity);
                    }
                );
                skins.Add(
                    new
                    {
                        skeleton = root,
                        joints = Enumerable.Range(first, pose.Length + 1).ToArray(),
                        inverseBindMatrices,
                    }
                );
                return skins.Count - 1;
            }
            foreach (
                var group in Parts
                    .Where(part => part.Positions.Length > 0 && part.Indices.Length > 0)
                    .GroupBy(part => part.SkinBinding?.Rig)
            )
            {
                var primitives = new List<object>();
                foreach (var mesh in group)
                {
                    ct.ThrowIfCancellationRequested();
                    var binding = mesh.SkinBinding;
                    var positions = binding?.Positions ?? mesh.Positions;
                    var normals = binding?.Normals ?? mesh.Normals;
                    int n = positions.Length;
                    if (n == 0 || mesh.Indices.Length == 0)
                        continue;
                    var lo = new Vector3(float.MaxValue);
                    var hi = new Vector3(float.MinValue);
                    foreach (var p in positions)
                    {
                        lo = Vector3.Min(lo, p);
                        hi = Vector3.Max(hi, p);
                    }
                    void Write(Vector3 v)
                    {
                        data.Write(v.X);
                        data.Write(v.Y);
                        data.Write(v.Z);
                    }
                    var scale = mesh.Surface?.PrimaryScale ?? Vector2.One;
                    var attributes = new Dictionary<string, int>
                    {
                        ["POSITION"] = Attribute(
                            n,
                            "VEC3",
                            () =>
                            {
                                foreach (var p in positions)
                                    Write(p);
                            },
                            [lo.X, lo.Y, lo.Z],
                            [hi.X, hi.Y, hi.Z]
                        ),
                        ["NORMAL"] = Attribute(
                            n,
                            "VEC3",
                            () =>
                            {
                                foreach (var v in normals)
                                    Write(
                                        v.LengthSquared() > 1e-12f
                                            ? Vector3.Normalize(v)
                                            : Vector3.UnitY
                                    );
                            }
                        ),
                        ["TEXCOORD_0"] = Attribute(
                            n,
                            "VEC2",
                            () =>
                            {
                                foreach (var uv in mesh.UV)
                                {
                                    data.Write(uv.X * scale.X);
                                    data.Write((1 - uv.Y) * scale.Y);
                                }
                            }
                        ),
                    };
                    var coordinates = mesh.ExtraCoordinates;
                    for (int channel = 0; channel < coordinates.Length; channel++)
                    {
                        var values = coordinates[channel];
                        attributes[$"TEXCOORD_{channel + 1}"] = Attribute(
                            n,
                            "VEC2",
                            () =>
                            {
                                foreach (var uv in values)
                                {
                                    data.Write(uv.X);
                                    data.Write(uv.Y);
                                }
                            }
                        );
                    }
                    if (binding != null)
                    {
                        for (int set = 0; set < binding.Width / 4; set++)
                        {
                            var start = set * 4;
                            void WriteInfluences(bool indicesOnly)
                            {
                                for (int vertex = 0; vertex < n; vertex++)
                                {
                                    int offset = vertex * binding.Width;
                                    bool empty = true;
                                    for (int slot = 0; slot < binding.Width; slot++)
                                        empty &= binding.Links[offset + slot].Weight == 0;
                                    for (int slot = 0; slot < 4; slot++)
                                    {
                                        var (bone, weight) = binding.Links[offset + start + slot];
                                        if (empty && start + slot == 0)
                                        {
                                            bone = binding.Rig.Names.Length;
                                            weight = 1;
                                        }
                                        if (indicesOnly)
                                            data.Write(checked((ushort)(weight > 0 ? bone : 0)));
                                        else
                                            data.Write(weight);
                                    }
                                }
                            }
                            attributes[$"JOINTS_{set}"] = Attribute(
                                n,
                                "VEC4",
                                () => WriteInfluences(true),
                                joints: true
                            );
                            attributes[$"WEIGHTS_{set}"] = Attribute(
                                n,
                                "VEC4",
                                () => WriteInfluences(false)
                            );
                        }
                    }
                    int indices = Attribute(
                        mesh.Indices.Length,
                        "SCALAR",
                        () =>
                        {
                            foreach (var index in mesh.Indices)
                                data.Write(index);
                        }
                    );
                    primitives.Add(
                        new
                        {
                            attributes,
                            indices,
                            material = Material(mesh.Surface),
                        }
                    );
                }
                int? skin = group.Key == null ? null : AddSkin(group.Key);
                roots.Add(nodes.Count);
                nodes.Add(new { mesh = meshes.Count, skin });
                meshes.Add(new { primitives });
            }
            if (meshes.Count == 0)
                throw new InvalidDataException("No geometry to export.");
            Align();
            var json = JsonSerializer.SerializeToUtf8Bytes(
                new
                {
                    asset = new { version = "2.0", generator = "SaintCoinach" },
                    scene = 0,
                    scenes = new[] { new { nodes = roots } },
                    nodes,
                    meshes,
                    skins = skins.Count == 0 ? null : skins,
                    accessors,
                    bufferViews = views,
                    buffers = new[] { new { byteLength = bin.Length } },
                    materials = materials.Count == 0 ? null : materials,
                    images = images.Count == 0 ? null : images,
                    textures = textures.Count == 0 ? null : textures,
                },
                new JsonSerializerOptions
                {
                    DefaultIgnoreCondition = System
                        .Text
                        .Json
                        .Serialization
                        .JsonIgnoreCondition
                        .WhenWritingNull,
                }
            );
            int padded = (json.Length + 3) & ~3;
            using (var output = new BinaryWriter(File.Create(temp)))
            {
                output.Write(0x46546C67);
                output.Write(2);
                output.Write(checked((uint)(28L + padded + bin.Length)));
                output.Write(padded);
                output.Write(0x4E4F534A);
                output.Write(json);
                for (int i = json.Length; i < padded; i++)
                    output.Write((byte)32);
                output.Write((uint)bin.Length);
                output.Write(0x004E4942);
                bin.Position = 0;
                var block = new byte[65536];
                while (bin.Read(block) is int size && size > 0)
                {
                    ct.ThrowIfCancellationRequested();
                    output.Write(block, 0, size);
                }
            }
            ct.ThrowIfCancellationRequested();
            File.Move(temp, path, true);
        }
        finally
        {
            File.Delete(temp);
        }
    }
}
