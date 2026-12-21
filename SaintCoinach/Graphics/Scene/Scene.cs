#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Text;
using System.Threading;
using SaintCoinach.Imaging;
using static System.FormattableString;
using G = SaintCoinach.Graphics;

namespace SaintCoinach.Graphics.Scene;

using SaintCoinach.Graphics.Preview;
using Vector2 = System.Numerics.Vector2;
using Vector3 = System.Numerics.Vector3;

public sealed record MeshData(
    Vector3[] Positions,
    Vector3[] Normals,
    Vector2[] UV,
    ushort[] Indices,
    StudioMaterial? Surface
)
{
    #region Properties

    internal MeshSkin? SkinBinding { get; set; }
    internal Vector2[][] ExtraCoordinates { get; init; } = [];
    public ResidentActor? Resident { get; init; }
    public string? ModelPath { get; init; }
    public bool IsWeapon =>
        ModelPath?.StartsWith("chara/weapon/", StringComparison.OrdinalIgnoreCase) == true;
    public int MeshIndex { get; init; }
    public int? Variant { get; init; }
    public Matrix4x4? StaticPlacement { get; init; }
    public SceneTransform? Movement { get; init; }
    public Vector3[]? WindWeights { get; init; }
    public Inspection.ObjectBehaviour? Behaviour { get; init; }
    public float SkyVisibility { get; init; } = 1;
    public uint[]? ShaderAttributes { get; init; }
    public float[]? WaterVertices { get; init; }
    public Vector2[]? SecondaryUV { get; init; }
    public System.Numerics.Vector4[]? VertexColor { get; init; }

    #endregion
}

public readonly record struct Camera(
    float Yaw,
    float Pitch,
    float Zoom,
    float X,
    float Y,
    bool Wire
)
{
    #region Properties

    public float Roll { get; init; }
    public bool FreeLook { get; init; }
    public Matrix4x4 Rotation =>
        FreeLook
            ? Matrix4x4.CreateRotationY(Yaw) * Matrix4x4.CreateRotationX(Pitch)
            : Matrix4x4.CreateFromYawPitchRoll(Yaw, Pitch, 0) * Matrix4x4.CreateRotationZ(Roll);

    #endregion

    public Camera Rotate(float dx, float dy, bool roll)
    {
        if (roll)
            return this with { Roll = Roll - dx * .012f };
        var (sin, cos) = MathF.SinCos(Roll);
        return this with
        {
            Yaw = Yaw + (dx * cos - dy * sin) * .012f,
            Pitch = Pitch + (dx * sin + dy * cos) * .012f,
        };
    }

    public static Camera Default => new(.35f, -.15f, 1, 0, 0, false);
}

public sealed partial class Scene
{
    #region Fields

    (G.BoneDeformer Data, int From, int To)? fit;
    (int First, int Second) stains;

    #endregion

    internal void FitBody(IO.PackCollection packs, int from, int to, Xiv.EquipmentSlot? slot)
    {
        fit = from == 0 || from == to ? null : (G.BoneDeformer.For(packs), from, to);
        stains =
            look != null && CharacterBuilder.SlotName(slot) is { } name
                ? (look.Get("Dye" + name), look.Get("Dye2" + name))
                : default;
    }

    CharacterLook? look;
    Dictionary<string, Matrix4x4> anchors = new();

    internal void Customize(CharacterLook? value, Dictionary<string, Matrix4x4> bind)
    {
        look = value;
        anchors = bind;
    }

    internal SceneRig? StaticRig { get; set; }
    internal string? AttachmentJoint { get; set; }
    internal SkinTone? Skin { get; set; }
    internal Action<G.Mesh, MeshData>? CaptureMesh;
    public List<MeshData> Parts { get; } = [];
    readonly Dictionary<string, StudioMaterial?> textures = new(StringComparer.OrdinalIgnoreCase);
    public IReadOnlySet<string> ModelPaths => modelPaths;
    readonly HashSet<string> modelPaths = new(StringComparer.OrdinalIgnoreCase);
    public IReadOnlySet<string> Missing => missing;
    readonly HashSet<string> missing = new(StringComparer.OrdinalIgnoreCase);
    public int Textured => Parts.Count(p => p.Surface != null);
    public int Triangles { get; private set; }
    public bool Limited { get; private set; }
    Vector3 min = new(float.MaxValue),
        max = new(float.MinValue);
    public Vector3 Center => (min + max) * .5f;
    public float Diameter => min.X > max.X ? 1 : Math.Max(.0001f, (max - min).Length());
    Vector3? focus;
    float? frameSize;

    #region Properties

    public Vector3 Focus => focus ?? Center;
    internal float BodyScale => look?.Height ?? 1;
    public float FrameSize => frameSize ?? Diameter / (look?.Height ?? 1);
    public Camera Home => !IsTerrain ? Camera.Default : Camera.Default with { Pitch = .65f };

    #endregion

    internal void FrameCharacter()
    {
        if (Parts.Count == 0)
            return;
        min = new(float.MaxValue);
        max = new(float.MinValue);
        foreach (var part in Parts)
        foreach (var v in part.Positions)
        {
            min = Vector3.Min(min, v);
            max = Vector3.Max(max, v);
        }
        focus = Center;
        frameSize = Math.Max(
            .01f,
            Math.Max(max.Y - min.Y, Math.Max(max.X - min.X, max.Z - min.Z)) * 1.08f
        );
    }

    internal void FrameEffect(Vector3 center, float size)
    {
        min = center - new Vector3(size * .5f);
        max = center + new Vector3(size * .5f);
        focus = center;
        frameSize = size;
    }

    public bool IsTerrain => territory;

    public void FrameTerrain()
    {
        // Ignore distant sky geometry for framing only. Zooming out still reveals it.
        var sample = Parts
            .SelectMany(mesh => mesh.Positions.Where((_, i) => i % 31 == 0))
            .ToArray();
        if (sample.Length < 100)
            return;
        (float Mid, float Range) Axis(Func<Vector3, float> axis)
        {
            var values = sample.Select(axis).Order().ToArray();
            float low = values[values.Length / 40],
                high = values[values.Length - 1 - values.Length / 40];
            return ((low + high) * .5f, high - low);
        }
        var x = Axis(v => v.X);
        var y = Axis(v => v.Y);
        var z = Axis(v => v.Z);
        focus = new(x.Mid, y.Mid, z.Mid);
        frameSize = Math.Max(Diameter / 8, new Vector3(x.Range, y.Range, z.Range).Length());
    }

    public int Vertices => Parts.Sum(p => p.Positions.Length);
    readonly HashSet<string> materialClients = new(StringComparer.OrdinalIgnoreCase);
    public IReadOnlySet<string> MaterialClients => materialClients;
    public string Summary =>
        $"{Parts.Count:N0} meshes   ·   {Textured} textured   ·   {Vertices:N0} vertices   ·   {Triangles:N0} faces"
        + (
            MaterialClients.Count > 0
                ? " · materials from " + string.Join(", ", MaterialClients)
                : ""
        )
        + (Limited ? "   ·   partial scene (budget)" : "");
    bool territory;
    int extraTriangles,
        extraMeshes;
    public bool FullGeometry { get; private set; }
    int TerrainTriangles => FullGeometry ? 18_000_000 : 6_500_000 + extraTriangles;
    int TerrainMeshes => FullGeometry ? 180_000 : 100_000 + extraMeshes;

    static bool Landmark(string path) => path.Contains("/aet/") || path.Contains("w_aet_");

    long detailBytes;

    internal static bool Vegetation(string path)
    {
        var name = Path.GetFileNameWithoutExtension(path);
        return name.Contains("tree", StringComparison.OrdinalIgnoreCase)
            || name.Contains("lef0", StringComparison.OrdinalIgnoreCase)
            || name.Contains("leaf", StringComparison.OrdinalIgnoreCase)
            || name.Contains("grass", StringComparison.OrdinalIgnoreCase)
            || name.Contains("plan", StringComparison.OrdinalIgnoreCase)
            || name.Contains("bush", StringComparison.OrdinalIgnoreCase)
            || name.Contains("ivy", StringComparison.OrdinalIgnoreCase)
            || name.Contains("wood", StringComparison.OrdinalIgnoreCase)
            || name.Contains("foli", StringComparison.OrdinalIgnoreCase);
    }

    const int MaxTriangles = 1_500_000,
        MaxParts = 25000;

    public static Scene FromModel(
        G.ModelFile file,
        CancellationToken ct,
        G.ImcVariant? variant = null
    )
    {
        var scene = new Scene();
        var path = file.Path.Split('/');
        if (path.Length >= 4 && path[0] == "chara")
        {
            string name = Path.GetFileNameWithoutExtension(file.Path);
            string key =
                path[1] is "equipment" or "accessory" && name.Length >= 5 ? name[..5] : path[2];
            string family = key.StartsWith('c') ? "human" : path[1];
            string skeleton = $"chara/{family}/{key}/skeleton/base/b0001/skl_{key}b0001.sklb";
            var packs = file.Pack.Collection;
            if (packs.FileExists(skeleton))
            {
                try
                {
                    scene.StaticRig = Motion.LoadRig(packs, skeleton, null, 1);
                }
                catch (Exception error)
                    when (error is IOException or InvalidDataException or NotSupportedException)
                {
                    scene.missing.Add(skeleton + " " + error.Message);
                }
            }
        }
        scene.Add(file.GetModelDefinition(), Matrix4x4.Identity, ct, variant: variant);
        return scene;
    }

    public void Merge(Scene other)
    {
        if (
            Parts.Count + other.Parts.Count > MaxParts
            || Parts.Concat(other.Parts).Select(p => p.Surface).Distinct().Count() > 320
            || Triangles + other.Triangles > MaxTriangles
        )
            throw new InvalidOperationException("Combined mesh exceeds the scene limit.");
        min = Vector3.Min(min, other.min);
        max = Vector3.Max(max, other.max);
        materialClients.UnionWith(other.MaterialClients);
        missing.UnionWith(other.missing);
        modelPaths.UnionWith(other.modelPaths);
        Parts.AddRange(other.Parts);
        Triangles += other.Triangles;
        Limited |= other.Limited;
    }

    static Vector3 ToNumerics(G.Vector3 v) => new(v.X, v.Y, v.Z);

    public void Add(G.TransformedModel? model, CancellationToken ct, bool low = false)
    {
        if (model?.Model == null)
            return;
        var transform = Transform(model.Translation, model.Rotation, model.Scale);
        Add(model.Model, transform, ct, low);
    }

    public void Add(
        G.ModelDefinition definition,
        Matrix4x4 transform,
        CancellationToken ct,
        bool low = false,
        G.ImcVariant? variant = null
    )
    {
        ct.ThrowIfCancellationRequested();
        if (Limited)
        {
            if (territory && low)
                RegisterDeferred(definition.File, transform);
            return;
        }
        if (!definition.AvailableQualities.Any())
            return;
        bool highest = territory && (FullGeometry || Landmark(definition.File.Path));
        var model = definition.GetModel(
            low && !highest
                ? definition.AvailableQualities.Last()
                : definition.AvailableQualities.First()
        );
        // Keep the original budget for complete coverage. Spend a separate allowance on
        // plants that collapse to crossed cards and thin railings in the distant LOD.
        if (territory && low && !highest && extraTriangles < 1_500_000 && extraMeshes < 16000)
        {
            var path = definition.File.Path;
            if (Vegetation(path) || path.Contains("fenc") || path.Contains("sak"))
            {
                var levels = definition.AvailableQualities.ToArray();
                foreach (var level in levels.SkipLast(1))
                {
                    var finer = definition.GetModel(level);
                    int delta =
                        finer.Meshes.Sum(x => x.Indices.Length / 3)
                        - model.Meshes.Sum(x => x.Indices.Length / 3);
                    int count = finer.Meshes.Length - model.Meshes.Length;
                    if (
                        delta > 3200 && levels.Length > 2 && level == levels[0]
                        || delta + extraTriangles > 1_500_000
                        || count + extraMeshes > 16000
                    )
                        continue;
                    extraTriangles += Math.Max(0, delta);
                    extraMeshes += Math.Max(0, count);
                    model = finer;
                    break;
                }
            }
        }
        if ((!low || territory) && definition.File.Path.Contains('/'))
            modelPaths.Add(definition.File.Path);
        if (
            territory
            && low
            && (
                Triangles + model.Meshes.Sum(m => m.Indices.Length / 3) > TerrainTriangles
                || Parts.Count + model.Meshes.Length > TerrainMeshes
            )
        )
        {
            Limited = true;
            RegisterDeferred(definition.File, transform);
            return;
        }
        int placementStart = Parts.Count;
        foreach (var mesh in model.Meshes)
        {
            ct.ThrowIfCancellationRequested();
            if (mesh.Indices.Length == 0 || mesh.Vertices.Length == 0)
                continue;
            if (
                Triangles + mesh.Indices.Length / 3 > (territory ? TerrainTriangles : MaxTriangles)
                || Parts.Count >= (territory ? TerrainMeshes : MaxParts)
            )
            {
                Limited = true;
                return;
            }
            var shape = look?.Shape(mesh, anchors);
            var palette = fit is { } rig ? rig.Data.Palette(mesh, rig.From, rig.To) : null;
            var points = new Vector3[mesh.Vertices.Length];
            var uv = new Vector2[points.Length];
            var normals = new Vector3[points.Length];
            var fittedTransforms =
                palette != null || shape != null ? new Matrix4x4[points.Length] : null;
            var normalMatrix = Matrix4x4.Invert(transform, out var inverse)
                ? Matrix4x4.Transpose(inverse)
                : transform;
            for (int i = 0; i < points.Length; i++)
            {
                var v = mesh.Vertices[i];
                if (v.Position is not { } pos)
                    throw new InvalidDataException("Mesh missing vertex positions");
                var fitted = transform;
                var normalTransform = normalMatrix;
                if (fittedTransforms != null)
                {
                    if (v.BlendIndices is uint indicesPacked && v.BlendWeights is { } weights)
                    {
                        Matrix4x4 Blend(Matrix4x4[] matrices) =>
                            G.BoneDeformer.Blend(
                                matrices,
                                indicesPacked,
                                new(weights.X, weights.Y, weights.Z, weights.W),
                                v.ExtraBlendIndices,
                                v.ExtraBlendWeights
                            );
                        if (palette != null)
                            fitted *= Blend(palette);
                        if (shape != null)
                            fitted *= Blend(shape);
                        if (Matrix4x4.Invert(fitted, out var inverseFit))
                            normalTransform = Matrix4x4.Transpose(inverseFit);
                    }
                    fittedTransforms[i] = fitted;
                }
                var p = Vector3.Transform(new Vector3(pos.X, pos.Y, pos.Z), fitted);
                if (!float.IsFinite(p.LengthSquared()))
                    throw new InvalidDataException("Non-finite vertex");
                if (v.Normal is { } n)
                {
                    var normal = Vector3.TransformNormal(ToNumerics(n), normalTransform);
                    if (normal.LengthSquared() > 1e-12f)
                        normals[i] = Vector3.Normalize(normal);
                }
                if (look != null)
                    p *= look.Height;
                points[i] = p;
                min = Vector3.Min(min, p);
                max = Vector3.Max(max, p);
                if (v.UV is { } u)
                    uv[i] = new(u.X, 1 - u.Y);
            }
            if (mesh.Indices.Length % 3 != 0 || mesh.Indices.Any(i => i >= points.Length))
                throw new InvalidDataException("Invalid mesh indices");
            var indices = mesh.Indices;
            if (
                (variant != null || look != null)
                && mesh.Parts.Length > 0
                && mesh.Parts.Sum(part => part.IndexCount) == indices.Length
            )
            {
                var visible = new List<ushort>();
                foreach (var part in mesh.Parts)
                {
                    int offset = part.IndexOffset - mesh.Header.IndexBufferOffset;
                    if (
                        offset < 0
                        || part.IndexCount % 3 != 0
                        || offset > indices.Length - part.IndexCount
                    )
                    {
                        visible = null;
                        break;
                    }
                    if (
                        part.Attributes.Any(a =>
                            look?.Visible(a.Name) == false
                            || variant is { } imc
                                && (a.AttributeMask & ~(uint)imc.AttributeMask) != 0
                        )
                    )
                        continue;
                    visible.AddRange(indices.AsSpan(offset, part.IndexCount));
                }
                if (visible != null)
                    indices = visible.ToArray();
            }
            if (indices.Length == 0)
                continue;
            var surface = Material(mesh, variant, low, ct);
            if (surface?.Shader == "characterocclusion.shpk")
                continue;
            if (look != null && surface?.Shader == "iris.shpk")
            {
                for (int i = 0; i < uv.Length; i++)
                {
                    var v = uv[i];
                    float scale = look.Enabled("EyeShape") ? 1.25f : 1.1f;
                    v = (v - new Vector2(.5f)) * scale + new Vector2(.5f);
                    float pad = 1f / surface.Color.Width;
                    uv[i] = new(
                        (Math.Clamp(v.X, pad, 1 - pad) + (points[i].X < 0 ? 1 : 0)) * .5f,
                        Math.Clamp(v.Y, .5f / surface.Color.Height, 1 - .5f / surface.Color.Height)
                    );
                }
            }
            MeshData data = new(points, normals, uv, indices, surface)
            {
                StaticPlacement =
                    territory && movement == null && shape == null && palette == null
                        ? transform
                        : null,
                Movement = movement,
                SkyVisibility = currentVisibility,
                Behaviour = currentBehaviour,
                ModelPath = definition.File.Path,
                MeshIndex = mesh.Index,
                Variant = variant?.MaterialId,
            };
            if (surface?.Waving == true)
            {
                data = data with
                {
                    WindWeights = mesh
                        .Vertices.Select(vertex =>
                            vertex.Color1 is { } color
                                ? new Vector3(color.X, color.Y, color.Z)
                                : Vector3.Zero
                        )
                        .ToArray(),
                };
            }
            if (surface?.Native?.Vertex != null)
            {
                static uint Pack(float x, float y, float z, float w)
                {
                    static uint Byte(float x) => (uint)Math.Clamp(x * 255 + .5f, 0, 255);
                    return Byte(x) | (Byte(y) << 8) | (Byte(z) << 16) | (Byte(w) << 24);
                }
                static uint Pair(float x, float y) =>
                    (uint)BitConverter.HalfToUInt16Bits((Half)x)
                    | ((uint)BitConverter.HalfToUInt16Bits((Half)y) << 16);
                uint Axis(int vertexIndex, G.Vector4? raw, Vector3 fallback)
                {
                    var axis = raw is { } t
                        ? new Vector3(2 * t.X - 1, 2 * t.Y - 1, 2 * t.Z - 1)
                        : fallback;
                    axis = Vector3.TransformNormal(
                        axis,
                        fittedTransforms?[vertexIndex] ?? transform
                    );
                    if (axis.LengthSquared() > 1e-8f)
                        axis = Vector3.Normalize(axis);
                    return Pack(
                        .5f + .5f * axis.X,
                        .5f + .5f * axis.Y,
                        .5f + .5f * axis.Z,
                        raw?.W ?? 1
                    );
                }
                var attributes = new uint[points.Length * TangentFrame.AttributeStride];
                for (int i = 0; i < points.Length; i++)
                {
                    var vertex = mesh.Vertices[i];
                    var t = vertex.UV ?? default;
                    attributes[TangentFrame.AttributeStride * i] = Pair(t.X, t.Y);
                    attributes[TangentFrame.AttributeStride * i + 1] = Pair(t.Z, t.W);
                    attributes[TangentFrame.AttributeStride * i + 2] = vertex.Color is { } c
                        ? Pack(c.X, c.Y, c.Z, c.W)
                        : uint.MaxValue;
                    attributes[TangentFrame.AttributeStride * i + 3] = Axis(
                        i,
                        vertex.Tangent1,
                        Vector3.UnitZ
                    );
                    attributes[TangentFrame.AttributeStride * i + 4] = Axis(
                        i,
                        vertex.Tangent2,
                        Vector3.UnitX
                    );
                    var extra = vertex.TexCoord1 ?? default;
                    int start = i * TangentFrame.AttributeStride;
                    attributes[start + 5] = Pair(extra.X, extra.Y);
                    attributes[start + 6] = Pair(extra.Z, extra.W);
                    TangentFrame
                        .Read(attributes, i)
                        .Orthogonalized(normals[i])
                        .Write(attributes, i);
                }
                data = data with { ShaderAttributes = attributes };
            }
            if (surface?.WaterNormals != null)
            {
                var stream = new float[points.Length * 36];
                int offset = 0;
                void Write(System.Numerics.Vector4 value)
                {
                    value.CopyTo(stream, offset);
                    offset += 4;
                }
                void Copy(G.Vector4? value, System.Numerics.Vector4 fallback) =>
                    Write(value is { } a ? new(a.X, a.Y, a.Z, a.W) : fallback);
                void Direction(int vertexIndex, G.Vector4? value, Vector3 fallback)
                {
                    var axis = value is { } t
                        ? new Vector3(t.X * 2 - 1, t.Y * 2 - 1, t.Z * 2 - 1)
                        : fallback;
                    axis = Vector3.TransformNormal(
                        axis,
                        fittedTransforms?[vertexIndex] ?? transform
                    );
                    if (axis.LengthSquared() > 1e-10f)
                        axis = Vector3.Normalize(axis);
                    Write(new(axis * .5f + new Vector3(.5f), value?.W ?? 1));
                }
                for (int i = 0; i < points.Length; i++)
                {
                    var v = mesh.Vertices[i];
                    Write(new(points[i], v.Position?.W ?? 1));
                    Write(new(normals[i], v.NormalW ?? 1));
                    Copy(v.Color, System.Numerics.Vector4.One);
                    Copy(v.Color1, default);
                    Copy(v.UV, default);
                    Copy(v.TexCoord1, default);
                    Copy(v.TexCoord2, default);
                    Direction(i, v.Tangent1, Vector3.UnitZ);
                    Direction(i, v.Tangent2, Vector3.UnitX);
                }
                data = data with { WaterVertices = stream };
            }
            // Follow the vertex declaration, including authored all-zero UV sets.
            // The renderer and exporter share the same decoded coordinate arrays.
            var extraCoordinates = new List<Vector2[]>();
            foreach (
                var declaration in mesh
                    .VertexFormat.Elements.Where(e =>
                        e.Attribute == G.VertexAttribute.UV && e.UsageIndex <= 2
                    )
                    .OrderBy(e => e.UsageIndex)
            )
            {
                bool packed =
                    declaration.DataType is G.VertexDataType.Half4 or G.VertexDataType.Single4;
                if (!packed && declaration.UsageIndex == 0)
                    continue;
                var first = declaration.UsageIndex == 0 ? null : new Vector2[points.Length];
                var second = packed ? new Vector2[points.Length] : null;
                for (int vertexIndex = 0; vertexIndex < points.Length; vertexIndex++)
                {
                    var vertex = mesh.Vertices[vertexIndex];
                    var coordinates =
                        (
                            declaration.UsageIndex switch
                            {
                                0 => vertex.UV,
                                1 => vertex.TexCoord1,
                                _ => vertex.TexCoord2,
                            }
                        ) ?? default;
                    if (first != null)
                        first[vertexIndex] = new(coordinates.X, coordinates.Y);
                    if (second != null)
                        second[vertexIndex] = new(coordinates.Z, coordinates.W);
                }
                if (first != null)
                    extraCoordinates.Add(first);
                if (second != null)
                    extraCoordinates.Add(second);
            }
            data = data with { ExtraCoordinates = extraCoordinates.ToArray() };
            if (surface?.ExtraUV == true)
            {
                data = data with
                {
                    SecondaryUV =
                        extraCoordinates.FirstOrDefault()
                        ?? mesh.Vertices.Select(vertex => new Vector2(
                                vertex.UV?.X ?? 0,
                                vertex.UV?.Y ?? 0
                            ))
                            .ToArray(),
                    VertexColor = mesh
                        .Vertices.Select(v =>
                            v.Color is { } c
                                ? new System.Numerics.Vector4(c.X, c.Y, c.Z, c.W)
                                : System.Numerics.Vector4.One
                        )
                        .ToArray(),
                };
            }
            Parts.Add(data);
            CaptureMesh?.Invoke(mesh, Parts[^1]);
            if (StaticRig != null)
                data.SkinBinding = AttachmentJoint is { } joint
                    ? MeshSkin.Attach(StaticRig, data, joint)
                    : MeshSkin.Bind(StaticRig, mesh, data, false);
            Triangles += indices.Length / 3;
        }
        if (territory && low)
            RegisterPlacement(definition.File, transform, placementStart);
    }

    StudioMaterial? Material(G.Mesh mesh, G.ImcVariant? variant, bool low, CancellationToken ct)
    {
        var binding = mesh.Material;
        var requested = variant ?? G.ImcVariant.Default;
        var packs = mesh.Model.Definition.File.Pack.Collection;
        string key =
            packs.DataDirectory.FullName
            + "|"
            + binding.ExactPath(requested)
            + "#"
            + requested.MaterialId
            + (
                closeUp ? "|near"
                : low ? "|overview"
                : "|model"
            );
        if (low && Landmark(mesh.Model.Definition.File.Path))
            key += "|landmark";
        key +=
            "|"
            + mesh.Model.Definition.Header.Waving
            + "|"
            + mesh.Model.Definition.Header.CastsShadow;
        if (stains != default)
            key += $"|{stains.First}/{stains.Second}";
        if (look != null && binding.Name.Contains("_fac_", StringComparison.OrdinalIgnoreCase))
            key += "|" + mesh.Model.Definition.File.Path + "|" + mesh.Header.IndexBufferOffset;
        if (textures.TryGetValue(key, out var cached))
            return cached;
        if (sliceExpired?.Invoke() == true)
        {
            string path = binding.ExactPath(requested);
            foreach (var prior in fallbackParts)
                if (
                    prior.Surface is { } preview
                    && string.Equals(path, preview.Path, StringComparison.OrdinalIgnoreCase)
                )
                {
                    waitingForMaps = true;
                    return preview;
                }
        }
        if (
            textures.Count
            >= (
                territory ? 1024
                : low ? 256
                : 48
            )
        )
        {
            missing.Add(binding.Name + " (budget)");
            return null;
        }
        try
        {
            G.Material? material = null;
            try
            {
                material = binding.Get(requested);
            }
            catch (FileNotFoundException) { }
            if (material == null || material.TexturesFiles.Any(x => x == null))
            {
                if (MaterialSources.Find(packs, binding, requested) is { } alternate)
                {
                    material = alternate;
                    var dir = alternate.File.Pack.Collection.DataDirectory;
                    materialClients.Add(dir.Parent?.Parent?.Name ?? dir.FullName);
                }
                else if (
                    material == null
                    || material.TexturesFiles is { Length: > 0 } maps && maps.All(x => x == null)
                )
                    throw new InvalidDataException("Material or referenced textures missing");
            }
            int bound =
                closeUp ? 1024
                : low ? 128
                : material.Shader.Equals(
                    "charactermultitile.shpk",
                    StringComparison.OrdinalIgnoreCase
                )
                    ? 1024
                : 512;
            if (territory && low)
            {
                bool plant =
                    Vegetation(material.File.Path)
                    || Vegetation(mesh.Model.Definition.File.Path)
                    || material.Shader == "grass.shpk";
                if (Landmark(mesh.Model.Definition.File.Path) || material.Shader == "crystal.shpk")
                    bound = 1024;
                else if (material.Shader is "water.shpk" or "river.shpk")
                    bound = 512;
                else if (FullGeometry)
                    bound = detailBytes < (768L << 20) ? 512 : 256;
                else if (plant && detailBytes < 384L << 20)
                    bound = 512;
                else if (detailBytes < 192L << 20)
                    bound = 256;
                if (!FullGeometry && bound > 128)
                    detailBytes += (long)bound * bound * 24;
            }
            cached = StudioMaterial.Read(material, bound, ct, Skin, look, mesh, stains);
            if (territory && low && FullGeometry && cached != null)
                detailBytes += cached.TextureBytes;
            if (cached == null)
                missing.Add(material.File.Path + " (no recognized texture)");
        }
        catch (Exception ex)
            when (ex is not OperationCanceledException and not OutOfMemoryException)
        {
            missing.Add(binding.Name + "   " + ex.Message);
        }
        return textures[key] = cached;
    }

    public Matrix4x4 GridTransform(int plane)
    {
        float step = MathF.Pow(2, MathF.Round(MathF.Log2(Math.Max(FrameSize, .001f) / 10)));
        float Snap(float value) => MathF.Round(value / step) * step;
        var origin =
            plane == 1
                ? new Vector3(Snap(Focus.X), 0, Snap(Focus.Z))
                : new Vector3(Snap(Focus.X), Snap(Focus.Y), 0);
        return Matrix4x4.CreateScale(step)
            * (plane == 1 ? Matrix4x4.CreateRotationX(MathF.PI / 2) : Matrix4x4.Identity)
            * Matrix4x4.CreateTranslation(origin);
    }

    public Pixels Render(Camera camera, int width, int height, CancellationToken token) =>
        Render(camera, width, height, token, null, 0);

    public Pixels Render(
        Camera camera,
        int width,
        int height,
        CancellationToken token,
        uint? background,
        int gridPlane
    ) => Render(camera, width, height, token, background, gridPlane, new RenderOptions());

    public sealed record RenderOptions(
        float Exposure = 1,
        float LightAngle = -.65f,
        float Cut = 0,
        bool Details = true,
        string? HiddenMaterial = null
    );

    public Pixels Render(
        Camera camera,
        int width,
        int height,
        CancellationToken token,
        uint? background,
        int gridPlane,
        RenderOptions options
    )
    {
        if (Parts.Count == 0)
            throw new InvalidDataException("No drawable meshes");
        int size = checked(width * height);
        var color = new byte[size * 4];
        var depth = new float[size];
        Array.Fill(depth, float.NegativeInfinity);
        for (int i = 0; i < size; i++)
        {
            if (background is uint rgb)
            {
                color[4 * i] = (byte)rgb;
                color[4 * i + 1] = (byte)(rgb >> 8);
                color[4 * i + 2] = (byte)(rgb >> 16);
                color[4 * i + 3] = 255;
                continue;
            }
            byte k = (byte)(17 + 12 * (i / width) / height);
            color[4 * i] = (byte)(k + 13);
            color[4 * i + 1] = (byte)(k + 5);
            color[4 * i + 2] = k;
            color[4 * i + 3] = 255;
        }
        var center = Focus;
        float scale = .88f * Math.Min(width, height) * camera.Zoom / FrameSize;
        var rotate = camera.Rotation;
        var key = Vector3.Normalize(
            new Vector3(MathF.Sin(options.LightAngle), .85f, MathF.Cos(options.LightAngle))
        );
        float spanWithOffset = Diameter + 2 * Vector3.Distance(Focus, Center);
        float clip = (.5f - options.Cut) * spanWithOffset * scale / .95f;
        var transform =
            Matrix4x4.CreateTranslation(-center)
            * rotate
            * Matrix4x4.CreateScale(scale, -scale, scale)
            * Matrix4x4.CreateTranslation(width * (.5f + camera.X), height * (.5f + camera.Y), 0);
        if (gridPlane != 0)
        {
            var basis = GridTransform(gridPlane) * transform;
            for (int axis = 0; axis < 2; axis++)
            for (int n = -16; n <= 16; n++)
            {
                Vector3 At(float t) =>
                    Vector3.Transform(
                        axis == 0 ? new Vector3(n, t, 0) : new Vector3(t, n, 0),
                        basis
                    );
                var a = At(-16);
                var b = At(16);
                int steps = Math.Max(1, (int)Math.Max(Math.Abs(a.X - b.X), Math.Abs(a.Y - b.Y)));
                for (int j = 0; j <= steps; j++)
                {
                    var p = Vector3.Lerp(a, b, j / (float)steps);
                    int x = (int)p.X,
                        y = (int)p.Y;
                    if ((uint)x >= width || (uint)y >= height)
                        continue;
                    int idx = (y * width + x) * 4;
                    for (int c = 0; c < 3; c++)
                        color[idx + c] = (byte)(
                            (color[idx + c] * 2 + (n % 4 == 0 ? 195 : 128)) / 3
                        );
                }
            }
        }
        foreach (var part in Parts)
        {
            token.ThrowIfCancellationRequested();
            if (options.HiddenMaterial != null && part.Surface?.Path == options.HiddenMaterial)
                continue;
            var normals = new Vector3[part.Normals.Length];
            for (int i = 0; i < normals.Length; i++)
                normals[i] = Vector3.TransformNormal(part.Normals[i], rotate);
            var p = new Vector3[part.Positions.Length];
            for (int i = 0; i < p.Length; i++)
                p[i] = Vector3.Transform(part.Positions[i], transform);
            var indices = part.Indices;
            for (int j = 0; j < indices.Length; j += 3)
            {
                if (j % 768 == 0)
                    token.ThrowIfCancellationRequested();
                var a = p[indices[j]];
                var b = p[indices[j + 1]];
                var c = p[indices[j + 2]];
                var ab = b - a;
                var ac = c - a;
                var normal = Vector3.Cross(ab, ac);
                if (MathF.Abs(normal.Z) < .0001f)
                    continue;
                int x0 = Math.Max(0, (int)MathF.Min(a.X, MathF.Min(b.X, c.X))),
                    x1 = Math.Min(width - 1, (int)MathF.Max(a.X, MathF.Max(b.X, c.X)));
                int y0 = Math.Max(0, (int)MathF.Min(a.Y, MathF.Min(b.Y, c.Y))),
                    y1 = Math.Min(height - 1, (int)MathF.Max(a.Y, MathF.Max(b.Y, c.Y)));
                if (x1 < x0 || y1 < y0)
                    continue;
                float inv = 1 / normal.Z;
                var ta = part.UV[indices[j]];
                var tb = part.UV[indices[j + 1]] - ta;
                var tc = part.UV[indices[j + 2]] - ta;
                var face = Vector3.Normalize(normal) * MathF.Sign(normal.Z);
                face.Y = -face.Y;
                var na = normals[indices[j]];
                var nb = normals[indices[j + 1]] - na;
                var nc = normals[indices[j + 2]] - na;
                var detail = options.Details ? part.Surface?.Detail : null;
                var tangent = Vector3.Zero;
                var bitangent = Vector3.Zero;
                float det = tb.X * tc.Y - tb.Y * tc.X;
                if (detail != null && MathF.Abs(det) > 1e-10f)
                {
                    tangent = Vector3.Normalize((ab * tc.Y - ac * tb.Y) * MathF.Sign(det));
                    bitangent = Vector3.Normalize((ac * tb.X - ab * tc.X) * MathF.Sign(det));
                    tangent.Y = -tangent.Y;
                    bitangent.Y = -bitangent.Y;
                }
                else
                    detail = null;
                for (int y = y0; y <= y1; y++)
                for (int x = x0; x <= x1; x++)
                {
                    float u = ((x + .5f - a.X) * ac.Y - (y + .5f - a.Y) * ac.X) * inv;
                    float v = (ab.X * (y + .5f - a.Y) - ab.Y * (x + .5f - a.X)) * inv;
                    if (u < 0 || v < 0 || u + v > 1)
                        continue;
                    int idx = y * width + x;
                    float z = a.Z + u * ab.Z + v * ac.Z;
                    if (z <= depth[idx] || options.Cut > 0 && z > clip)
                        continue;
                    var n = na + nb * u + nc * v;
                    n = n.LengthSquared() > 1e-10f ? Vector3.Normalize(n) : face;
                    if (n.Z < 0)
                        n = -n;
                    var t = ta + tb * u + tc * v;
                    t = new Vector2(t.X, 1 - t.Y) * (part.Surface?.PrimaryScale ?? Vector2.One);
                    t.X -= MathF.Floor(t.X);
                    t.Y -= MathF.Floor(t.Y);
                    if (detail != null)
                    {
                        int d =
                            4
                            * (
                                (int)(t.Y * detail.Height) * detail.Width
                                + (int)(t.X * detail.Width)
                            );
                        if ((uint)(d + 2) < detail.Bgra.Length)
                        {
                            float nx = detail.Bgra[d + 2] / 127.5f - 1,
                                ny = detail.Bgra[d + 1] / 127.5f - 1;
                            var bumped =
                                n * MathF.Sqrt(Math.Max(.001f, 1 - nx * nx - ny * ny))
                                + tangent * nx
                                + bitangent * ny;
                            if (bumped.LengthSquared() > 1e-10f)
                                n = Vector3.Normalize(bumped);
                        }
                    }
                    float lighting =
                        (.44f + .62f * MathF.Max(0, Vector3.Dot(key, n)) + .08f * (1 - n.Z))
                        * options.Exposure;
                    float f = camera.Wire
                        ? (Math.Min(Math.Min(u, v), 1 - u - v) < .055f ? 1 : .13f)
                        : lighting;
                    if (!camera.Wire && part.Surface?.Color is { } texture)
                    {
                        int tx = Math.Clamp((int)(t.X * texture.Width), 0, texture.Width - 1);
                        int ty = Math.Clamp((int)(t.Y * texture.Height), 0, texture.Height - 1);
                        int o = (ty * texture.Width + tx) * 4;
                        if (texture.Bgra[o + 3] < 100)
                            continue;
                        depth[idx] = z;
                        for (int ch = 0; ch < 3; ch++)
                            color[idx * 4 + ch] = (byte)Math.Min(255, texture.Bgra[o + ch] * f);
                        continue;
                    }
                    depth[idx] = z;
                    color[idx * 4] =
                        color[idx * 4 + 1] =
                        color[idx * 4 + 2] =
                            (byte)Math.Min(255, 218 * f);
                }
            }
        }
        return new(width, height, color, Summary);
    }

    public void Export(string path, CancellationToken token)
    {
        var temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var w = new StreamWriter(temp, false, new UTF8Encoding(false)))
            {
                if (path.EndsWith(".fbx", StringComparison.OrdinalIgnoreCase))
                    WriteFbx(w, token);
                else
                {
                    int start = 1;
                    foreach (var (i, part) in Parts.Index())
                    {
                        token.ThrowIfCancellationRequested();
                        w.WriteLine($"o mesh_{i}");
                        foreach (var p in part.Positions)
                            w.WriteLine(Invariant($"v {p.X:R} {p.Y:R} {p.Z:R}"));
                        foreach (var t in part.UV)
                            w.WriteLine(Invariant($"vt {t.X:R} {t.Y:R}"));
                        var indices = part.Indices;
                        for (int j = 0; j < indices.Length; j += 3)
                        {
                            int a = start + indices[j],
                                b = start + indices[j + 1],
                                c = start + indices[j + 2];
                            w.WriteLine($"f {a}/{a} {b}/{b} {c}/{c}");
                        }
                        start += part.Positions.Length;
                    }
                }
            }
            File.Move(temp, path, true);
        }
        finally
        {
            if (File.Exists(temp))
                File.Delete(temp);
        }
    }

    void WriteFbx(TextWriter w, CancellationToken ct)
    {
        w.WriteLine(
            "; FBX 7.4.0 project file\nFBXHeaderExtension: {\n FBXHeaderVersion: 1003\n FBXVersion: 7400\n}\nObjects: {"
        );
        foreach (var (index, m) in Parts.Index())
        {
            ct.ThrowIfCancellationRequested();
            long id = 1000 + index * 2;
            w.WriteLine($" Geometry: {id}, \"Geometry::Mesh{index}\", \"Mesh\" {{");
            w.WriteLine(
                $"  Vertices: *{m.Positions.Length * 3} {{\n   a: "
                    + string.Join(
                        ",",
                        m.Positions.Select(p => Invariant($"{p.X:R},{p.Y:R},{p.Z:R}"))
                    )
                    + "\n  }"
            );
            w.WriteLine(
                $"  PolygonVertexIndex: *{m.Indices.Length} {{\n   a: "
                    + string.Join(",", m.Indices.Select((n, i) => i % 3 == 2 ? -1 - n : (int)n))
                    + "\n  }\n }"
            );
            w.WriteLine(
                $" Model: {id + 1}, \"Model::Mesh{index}\", \"Mesh\" {{\n  Version: 232\n }}"
            );
        }
        w.WriteLine("}\nConnections: {");
        for (int i = 0; i < Parts.Count; i++)
        {
            int id = 1000 + i * 2;
            w.WriteLine($" C: \"OO\",{id},{id + 1}\n C: \"OO\",{id + 1},0");
        }
        w.WriteLine("}");
    }
}
