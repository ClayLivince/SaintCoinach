#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using SaintCoinach.Imaging;
using SaintCoinach.Inspection;
using Block = SaintCoinach.Inspection.AvfxBlock;

namespace SaintCoinach.Graphics.Effect;

using SaintCoinach.Graphics.Scene;
using Vector2 = System.Numerics.Vector2;
using Vector3 = System.Numerics.Vector3;
using Vector4 = System.Numerics.Vector4;

public sealed partial class Effect
{
    static readonly Pixels White = new(1, 1, [255, 255, 255, 255]);

    readonly record struct Vertex(Vector3 Position, AvfxVertex Source);

    public readonly record struct ParticleAttributes(
        Vector4 Uv01,
        Vector4 Uv23,
        Vector3 Normal,
        Vector3 Tangent
    );

    readonly Dictionary<Pixels, Pixels[]> cubeFaces = [];
    ParticleAttributes[] attributes = [];
    public ReadOnlySpan<ParticleAttributes> Attributes => attributes.AsSpan(0, attributeCount);
    int attributeCount;

    sealed record Mesh(Vertex[] Vertices, ushort[] Indices, float Radius);

    public readonly record struct TextureLayer(
        Pixels Texture,
        Matrix3x2 Transform,
        int Address,
        bool Distorted,
        int ColorOperation,
        int AlphaOperation
    );

    public readonly record struct Draw(
        Pixels Texture,
        int First,
        int Count,
        int Mode,
        bool Depth,
        bool Write,
        Pixels? Distortion,
        float Power,
        bool Screen,
        int WrapU,
        int WrapV,
        Pixels? Second,
        Vector2 Ratio,
        Vector2 Bias,
        int Combine,
        int AlphaMode,
        int SecondU,
        int SecondV,
        Vector2 WarpRatio,
        Vector2 WarpBias,
        Vector2 Cross,
        Vector2 WarpCross
    )
    {
        #region Properties

        public ShPk.Dx11ShaderPack.Stage? ColorProgram { get; init; }
        public TextureLayer? Third { get; init; }
        public TextureLayer? Fourth { get; init; }
        public TextureLayer? Reflection { get; init; }
        public TextureLayer? Normal { get; init; }
        public Pixels? Palette { get; init; }
        public int PaletteBorder { get; init; }
        public float PaletteOffset { get; init; }
        public float ReflectionPower { get; init; }
        public float NormalPower { get; init; }
        public Pixels[]? ReflectionFaces { get; init; }
        public float FresnelPower { get; init; }
        public Vector4 RimBegin { get; init; }
        public Vector4 RimEnd { get; init; }
        public bool Model { get; init; }
        public AvfxBlendMode Blend => Screen ? AvfxBlendMode.Alpha : BlendFor(Mode);
        public bool DistortPrimary { get; init; }
        public bool DistortSecondary { get; init; }
        public int DistortionAddress { get; init; }
        public bool Premultiply =>
            Blend is AvfxBlendMode.Multiply or AvfxBlendMode.Screen or AvfxBlendMode.Reverse;
        public bool IgnoreRgb { get; init; }
        public bool IgnoreAlpha { get; init; }

        #endregion
    }

    readonly Dictionary<Block, ShPk.Dx11ShaderPack.Stage> colorPrograms = [];

    public (float Blur, float Split) FilterAt(float seconds)
    {
        float blur = 0,
            split = 0;
        float now = seconds * 60;
        foreach (var (data, type, start, end) in filters)
        {
            if (now < start || now >= end)
                continue;
            float age = now - start;
            float strength = data.Value(AvfxTag.Strength, age, 1);
            if (type == AvfxEffectorKind.RadialBlur)
                blur += strength * data.Value(AvfxTag.Length, age, .2f);
            if (type == AvfxEffectorKind.ChromaticAberration)
                split += strength * data.Value(AvfxTag.SeparationStrength, age, .1f);
        }
        return (Math.Clamp(blur, -1, 1), Math.Clamp(split, -1, 1));
    }

    readonly List<Draw> draws = [];
    public IReadOnlyList<Draw> Draws => draws;
    float[] stream = [];

    #region Properties

    public ReadOnlySpan<float> Stream => stream;
    public int Used { get; private set; }
    public Scene Stage { get; } = new();
    public bool HasModels => sprites.Any(sprite => sprite.Geometry != null);

    #endregion

    // Model injection is a separate stream from the indexed render mesh.
    static Vector3[]? ReadPoints(AvfxModel model, ref int budget)
    {
        if (model.EmissionCount < 0)
            return ReadMesh(model, ref budget)
                ?.Vertices.Select(vertex => vertex.Position)
                .ToArray();
        int count = model.OrderCount < 0 ? model.EmissionCount : model.OrderCount;
        if (count > 65536 || model.EmissionCount > 65536 || (budget -= count) < 0)
            return null;
        var points = new Vector3[count];
        for (int i = 0; i < count; i++)
        {
            int index = model.OrderCount < 0 ? i : model.Order[i];
            if (index >= model.EmissionCount)
                return null;
            points[i] = model.Emissions[index].Position;
            if (!float.IsFinite(points[i].LengthSquared()))
                return null;
        }
        return points;
    }

    static Mesh? ReadMesh(AvfxModel model, ref int budget)
    {
        if (
            model.VertexCount is <= 0 or > 65536
            || model.TriangleCount <= 0
            || (budget -= model.TriangleCount * 3 + model.VertexCount) < 0
        )
            return null;
        var vertices = new Vertex[model.VertexCount];
        float radius = 0;
        for (int i = 0; i < vertices.Length; i++)
        {
            var source = model.Vertices[i];
            var position = new Vector3(source.Position.X, source.Position.Y, source.Position.Z);
            if (!float.IsFinite(position.LengthSquared() + source.Uv0.LengthSquared()))
                return null;
            vertices[i] = new(position, source);
            radius = MathF.Max(radius, position.Length());
        }
        var indices = new ushort[model.TriangleCount * 3];
        int next = 0;
        foreach (var triangle in model.Triangles)
        {
            if (
                triangle.A >= vertices.Length
                || triangle.B >= vertices.Length
                || triangle.C >= vertices.Length
            )
                return null;
            indices[next++] = triangle.A;
            indices[next++] = triangle.B;
            indices[next++] = triangle.C;
        }
        return new(vertices, indices, radius);
    }

    #region Fields

    // A vertex has XYZ, RGB, UV, alpha and one reserved float.
    const int FloatsPerVertex = 10;
    const int MaxVertices = 300_000;

    #endregion

    public void Build(
        float seconds,
        Matrix4x4 camera,
        EffectPlacement? placement = null,
        EffectPose? actor = null,
        Vector3? eye = null,
        ParticleFilter? filter = null,
        Action<ParticleTrace>? trace = null
    )
    {
        Used = attributeCount = 0;
        draws.Clear();
        if (weatherParticles is { } weather)
        {
            BuildWeather(weather, seconds, camera);
            return;
        }
        if (seconds < 0 || seconds > Duration)
            return;
        float now = seconds * 60;
        var visible =
            new List<(int Index, Sprite Sprite, float Frame, Matrix4x4 Matrix, float Depth)>();
        for (int index = 0; index < sprites.Count; index++)
        {
            if (filter is { } selection && !selection.Includes(index))
                continue;
            var sprite = sprites[index];
            float frame = now - sprite.Born;
            if (frame < 0 || frame >= sprite.Life + sprite.Hold)
                continue;
            int end = sprite.Particle.Int(AvfxTag.LoopEnd),
                begin = sprite.Particle.Int(AvfxTag.LoopPointStart);
            if (sprite.Hold > 0 && frame >= end)
                frame =
                    frame >= end + sprite.Hold
                        ? frame - sprite.Hold
                        : begin + (frame - begin) % (end - begin);
            var matrix = Pose(sprite, frame, camera, placement, actor, eye);
            if (
                eye is { } origin
                && sprite.Geometry == null
                && !sprite.Screen
                && sprite.Particle.Int(AvfxTag.DepthOffsetType) == 0
                && sprite.Particle.Scalar(AvfxTag.DepthOffset) is > 0 and var offset
                && float.IsFinite(offset)
            )
            {
                var delta = origin - matrix.Translation;
                float distance = delta.Length();
                if (distance > 0 && float.IsFinite(distance))
                    matrix.Translation += delta * Math.Min(.5f, offset / distance);
            }
            float depth = Vector3.Transform(matrix.Translation, camera).Z;
            if (float.IsFinite(depth))
                visible.Add((index, sprite, frame, matrix, depth));
        }
        foreach (
            var (index, sprite, frame, matrix, _) in visible
                .OrderBy(v => v.Sprite.Particle.Int(AvfxTag.DrawPriority))
                .ThenByDescending(v => v.Sprite.Particle.Int(AvfxTag.IsDepthWrite))
                .ThenBy(v => v.Depth)
        )
        {
            if (
                !TryAppendSprite(sprite, frame, matrix, now, camera, placement, actor, index, trace)
            )
                break;
        }
    }

    // False means that the shared vertex buffer is full. An invisible particle just skips this draw.
    private bool TryAppendSprite(
        Sprite sprite,
        float particleFrame,
        Matrix4x4 transform,
        float now,
        Matrix4x4 camera,
        EffectPlacement? placement,
        EffectPose? actor,
        int index,
        Action<ParticleTrace>? trace
    )
    {
        var inheritedColor = sprite.Link.Int(AvfxTag.ParentInfluenceColor, 2) switch
        {
            0 => Vector4.One,
            1 => sprite.Emitter.Tint(sprite.Born - sprite.Start),
            _ => sprite.Emitter.Tint(now - sprite.Start),
        };
        var tint =
            RevisionColor
            * sprite.Particle.Tint(particleFrame + Math.Max(0, sprite.Link.Int(AvfxTag.StartFrame)))
            * inheritedColor
            * (placement?.Color ?? Vector4.One);
        if (!(tint.W > .001f))
            return true;
        var primary = sprite.Particle.Get(sprite.PrimarySlot);
        var secondary = sprite.Second == null ? null : sprite.Particle.Get(AvfxTag.ColorTexture2);
        var distortion = sprite.Particle.Get(AvfxTag.DistortionTexture);
        bool Distorts(Block? slot)
        {
            if (sprite.Distortion == null || distortion == null || slot == null)
                return false;
            var target = slot.Int(AvfxTag.UvSetIndex) switch
            {
                1 => AvfxTag.DistortUv2,
                2 => AvfxTag.DistortUv3,
                3 => AvfxTag.DistortUv4,
                _ => AvfxTag.DistortUv1,
            };
            return distortion.Int(target) != 0;
        }
        var sets = sprite.Particle.All(AvfxTag.UvSet);
        // AVFX mesh UVs are centered. Generated vertices below start at the top left.
        var uv0 = UvTransform(0);
        var uv1 = UvTransform(1);
        var uv2 = UvTransform(2);
        var uv3 = UvTransform(3);
        Matrix3x2 TransformUv(Block? slot) =>
            slot?.Int(AvfxTag.UvSetIndex) switch
            {
                1 => uv1,
                2 => uv2,
                3 => uv3,
                _ => uv0,
            };
        Matrix3x2 UvTransform(int index)
        {
            if (index >= sets.Count)
                return Matrix3x2.CreateTranslation(.5f, .5f);
            var set = sets[index];
            return Matrix3x2.CreateScale(set?.XY(AvfxTag.Scale, particleFrame, 1) ?? Vector2.One)
                * Matrix3x2.CreateRotation(set?.Value(AvfxTag.Rotation, particleFrame) ?? 0)
                * Matrix3x2.CreateTranslation(
                    new Vector2(.5f) + (set?.XY(AvfxTag.Scroll, particleFrame) ?? Vector2.Zero)
                );
        }
        var primaryUv = TransformUv(
            sprite.Screen && sprite.Distortion != null ? distortion : primary
        );
        if (!Matrix3x2.Invert(primaryUv, out var inverseUv))
            inverseUv = Matrix3x2.Identity;
        TextureLayer? Layer(Pixels? texture, AvfxTag role)
        {
            if (texture == null || sprite.Particle.Get(role) is not { } slot)
                return null;
            return new TextureLayer(
                texture,
                inverseUv * TransformUv(slot),
                slot.Int(AvfxTag.TextureBorderU) + 4 * slot.Int(AvfxTag.TextureBorderV),
                Distorts(slot),
                slot.Int(AvfxTag.TextureCalculateColor),
                role == AvfxTag.ReflectionTexture ? 3 : slot.Int(AvfxTag.TextureCalculateAlpha)
            );
        }
        var second = inverseUv * TransformUv(secondary);
        var warp = inverseUv * TransformUv(distortion);
        var simple =
            sprite.Particle.Int(AvfxTag.SimpleAnimEnable) != 0
            && sprite.Particle.ParticleKind is AvfxParticleKind.Powder or AvfxParticleKind.Line
                ? sprite.Particle.Get(AvfxTag.Simple)
                : null;
        int firstVertex = Used / FloatsPerVertex;
        var block = sprite.Particle.Get(AvfxTag.Data);
        var type = sprite.Particle.ParticleKind;
        bool ring = type is AvfxParticleKind.DecalRing or AvfxParticleKind.Disc;
        bool quadrant = UsesQuadrantMask(sprite, type);
        int segments =
            type == AvfxParticleKind.Polyline
                ? Math.Clamp(block?.Int(AvfxTag.PointCount, 12) ?? 12, 2, 48) - 1
                : 1;
        int sides =
            type == AvfxParticleKind.Polygon
                ? Math.Clamp((int)(block?.Value(AvfxTag.Count, particleFrame, 6) ?? 6), 3, 64)
                : 0;
        int steps = Math.Clamp(block?.Int(AvfxTag.PartsCount, 32) ?? 32, 8, 96);
        int vertexCount =
            sprite.Geometry?.Indices.Length
            ?? (
                ring ? steps * 6
                : type == AvfxParticleKind.Polygon ? sides * 3
                : type == AvfxParticleKind.Windmill ? (quadrant ? 48 : 12)
                : segments * 6
            );
        int copies = simple == null ? 1 : Math.Clamp(simple.Int(AvfxTag.CreateCount, 1), 1, 512);
        if (simple != null)
            vertexCount = copies * 6;
        if (firstVertex + vertexCount > MaxVertices)
            return false;
        if (Stream.Length < Used + FloatsPerVertex * vertexCount)
            Array.Resize(
                ref stream,
                Math.Max(
                    Used + FloatsPerVertex * vertexCount,
                    Math.Min(MaxVertices * FloatsPerVertex, Stream.Length * 2 + 4096)
                )
            );
        bool nativeAttributes = colorPrograms.ContainsKey(sprite.Particle);
        Matrix4x4 normalMatrix = default;
        if (nativeAttributes)
        {
            if (sprite.Geometry != null && Matrix4x4.Invert(transform, out var inverseModel))
                normalMatrix = Matrix4x4.Transpose(inverseModel);
            if (attributes.Length < firstVertex + vertexCount)
                Array.Resize(ref attributes, Stream.Length / FloatsPerVertex);
        }
        void Emit(
            Vector3 p,
            Vector2 tex,
            Vector4 color,
            bool world = false,
            AvfxVertex? modelVertex = null
        )
        {
            if (!world)
                p = Vector3.Transform(p, transform);
            var centered = tex - new Vector2(.5f);
            if (nativeAttributes)
            {
                var normal = Vector3.UnitZ;
                var tangent = Vector3.UnitX;
                if (modelVertex is { } model)
                {
                    static Vector3 Direction(Vector4 value, Matrix4x4 matrix, Vector3 fallback)
                    {
                        var direction = Vector3.TransformNormal(
                            new Vector3(value.X, value.Y, value.Z),
                            matrix
                        );
                        return direction.LengthSquared() > 1e-9f
                            ? Vector3.Normalize(direction)
                            : fallback;
                    }
                    normal = Direction(model.Normal, normalMatrix, normal);
                    tangent = Direction(model.Tangent, transform, tangent);
                }
                static Vector4 Pack(Vector2 first, Vector2 second) =>
                    new(first, second.X, second.Y);
                int vertex = Used / FloatsPerVertex;
                attributes[vertex] = new ParticleAttributes(
                    Pack(
                        Vector2.Transform(modelVertex?.Uv0 ?? centered, uv0),
                        Vector2.Transform(modelVertex?.Uv1 ?? centered, uv1)
                    ),
                    Pack(
                        Vector2.Transform(modelVertex?.Uv2 ?? centered, uv2),
                        Vector2.Transform(modelVertex?.Uv3 ?? centered, uv3)
                    ),
                    normal,
                    tangent
                );
                attributeCount = vertex + 1;
            }
            tex = Vector2.Transform(centered, primaryUv);
            color *= tint;
            stream[Used++] = p.X;
            stream[Used++] = p.Y;
            stream[Used++] = p.Z;
            stream[Used++] = color.X;
            stream[Used++] = color.Y;
            stream[Used++] = color.Z;
            stream[Used++] = tex.X;
            stream[Used++] = tex.Y;
            stream[Used++] = color.W;
            stream[Used++] = 0;
        }

        if (simple != null)
        {
            EmitSimpleParticles(simple);
            vertexCount = Used / FloatsPerVertex - firstVertex;
            if (vertexCount == 0)
                return true;
        }
        else if (sprite.Geometry is { } mesh)
            EmitMesh(mesh);
        else if (
            type is AvfxParticleKind.Line or AvfxParticleKind.Laser or AvfxParticleKind.Polyline
        )
            EmitRibbon();
        else if (type == AvfxParticleKind.Polygon)
            EmitPolygon();
        else if (ring)
            EmitRing();
        else
            EmitBillboard();
        var draw = new Draw(
            sprite.Texture,
            firstVertex,
            vertexCount,
            sprite.Particle.Int(AvfxTag.DrawModeType),
            sprite.Particle.Int(AvfxTag.IsDepthTest, 1) != 0,
            sprite.Particle.Int(AvfxTag.IsDepthWrite) != 0,
            sprite.Distortion,
            distortion?.Value(AvfxTag.DistortionPower, particleFrame, .02f) ?? 0,
            sprite.Screen,
            primary?.Int(AvfxTag.TextureBorderU) ?? 0,
            primary?.Int(AvfxTag.TextureBorderV) ?? 0,
            sprite.Second,
            new(second.M11, second.M22),
            second.Translation,
            secondary?.Int(AvfxTag.TextureCalculateColor) ?? 0,
            secondary?.Int(AvfxTag.TextureCalculateAlpha) ?? 0,
            secondary?.Int(AvfxTag.TextureBorderU) ?? 0,
            secondary?.Int(AvfxTag.TextureBorderV) ?? 0,
            new(warp.M11, warp.M22),
            warp.Translation,
            new(second.M21, second.M12),
            new(warp.M21, warp.M12)
        )
        {
            Third = Layer(sprite.Third, AvfxTag.ColorTexture3),
            Fourth = Layer(sprite.Fourth, AvfxTag.ColorTexture4),
            Normal = Layer(sprite.Normal, AvfxTag.NormalTexture),
            Reflection = Layer(sprite.Reflection, AvfxTag.ReflectionTexture),
            Palette = sprite.Palette,
            PaletteBorder =
                sprite.Particle.Get(AvfxTag.PaletteTexture)?.Int(AvfxTag.PaletteBorder, 1) ?? 1,
            PaletteOffset =
                sprite
                    .Particle.Get(AvfxTag.PaletteTexture)
                    ?.Value(AvfxTag.PaletteOffset, particleFrame)
                ?? 0,
            ReflectionPower =
                sprite
                    .Particle.Get(AvfxTag.ReflectionTexture)
                    ?.Value(AvfxTag.ReflectionPower, particleFrame, 1)
                ?? 1,
            ReflectionFaces =
                sprite.Reflection == null ? null : cubeFaces.GetValueOrDefault(sprite.Reflection),
            NormalPower =
                sprite
                    .Particle.Get(AvfxTag.NormalTexture)
                    ?.Value(AvfxTag.NormalPower, particleFrame, 1)
                ?? 1,
            FresnelPower = block?.Value(AvfxTag.FresnelPower, particleFrame, 1) ?? 1,
            RimBegin = block?.Tint(particleFrame, AvfxTag.BeginColor) ?? Vector4.One,
            RimEnd = block?.Tint(particleFrame, AvfxTag.EndColor) ?? Vector4.One,
            ColorProgram = colorPrograms.GetValueOrDefault(sprite.Particle),
            DistortPrimary = sprite.Screen || Distorts(primary),
            DistortSecondary = Distorts(secondary),
            DistortionAddress =
                (distortion?.Int(AvfxTag.TextureBorderU) ?? 0)
                + 4 * (distortion?.Int(AvfxTag.TextureBorderV) ?? 0),
            Model = sprite.Geometry != null,
            IgnoreRgb =
                sprite.PrimarySlot == AvfxTag.ColorTexture1
                && primary?.Int(AvfxTag.TextureCalculateColor, 1) == 0,
            IgnoreAlpha =
                sprite.PrimarySlot == AvfxTag.ColorTexture1
                && primary?.Int(AvfxTag.TextureCalculateAlpha, 1) == 0,
        };
        // Capture before coalescing: each record identifies one scheduled particle.
        if (trace != null)
            trace(DescribeParticle(sprite, index, particleFrame, transform, primaryUv, draw));
        if (
            Draws.Count > 0
            && (Draws[^1] with { First = firstVertex, Count = vertexCount }) == draw
        )
            draws[^1] = Draws[^1] with { Count = Draws[^1].Count + vertexCount };
        else
            draws.Add(draw);

        return true;

        void EmitMesh(Mesh mesh)
        {
            foreach (var index in mesh.Indices)
            {
                var vertex = mesh.Vertices[index];
                var source = vertex.Source;
                var uv = primary?.Int(AvfxTag.UvSetIndex) switch
                {
                    1 => source.Uv1,
                    2 => source.Uv2,
                    3 => source.Uv3,
                    _ => source.Uv0,
                };
                Emit(
                    vertex.Position,
                    uv + new Vector2(.5f),
                    source.NormalizedColor,
                    modelVertex: source
                );
            }
        }
        void EmitSimpleParticles(Block simple)
        {
            // Remade slots repeat their initial random choices on each life.
            var placementMatrix =
                ParentTransform(sprite, particleFrame, camera)
                * Revision
                * Attachment(
                    sprite,
                    particleFrame + sprite.Born - sprite.BaseTime,
                    camera,
                    placement,
                    actor
                );
            float widthScale = Vector3.TransformNormal(Vector3.UnitX, placementMatrix).Length();
            float heightScale = Vector3.TransformNormal(Vector3.UnitY, placementMatrix).Length();
            int groupSize = Math.Max(1, simple.Int(AvfxTag.BlockNum, 1));
            int per = Math.Clamp(simple.Int(AvfxTag.CreateIntervalCount, 1), 1, copies);
            int interval = Math.Clamp(simple.Int(AvfxTag.CreationInterval, 1), 0, 1800);
            int lifetime = simple.Int(AvfxTag.CreateIntervalLife, -1);
            var inverse = Matrix4x4.Transpose(camera);
            var right = Vector3.TransformNormal(Vector3.UnitX, inverse);
            var up = Vector3.TransformNormal(Vector3.UnitY, inverse);
            var view = Vector3.TransformNormal(Vector3.UnitZ, inverse);
            int columns = Math.Clamp(simple.Int(AvfxTag.UvCellU), 1, 1024),
                rows = Math.Clamp(simple.Int(AvfxTag.UvCellV), 1, 1024);
            int cells = columns * rows,
                step = Math.Clamp(simple.Int(AvfxTag.UvInterval), 0, 65535);
            int randomStart = Math.Clamp(simple.Int(AvfxTag.UvNoRandom), 0, int.MaxValue - 1);
            int loops = simple.Int(AvfxTag.UvLoopCount);
            var cellSize = new Vector2(1f / columns, 1f / rows);
            for (int slot = 0; slot < copies; slot++)
            {
                uint seed = unchecked(
                    (uint)(12345 + slot * 73856093 + (int)(sprite.Spin.X * 16777216))
                );
                float Unit(uint lane)
                {
                    // Keep random attributes independent when an optional field is absent.
                    uint n = unchecked(seed + lane * 0x9E3779B9u);
                    n = unchecked((n ^ (n >> 16)) * 0x7feb352du);
                    n = unchecked((n ^ (n >> 15)) * 0x846ca68bu);
                    return ((n ^ (n >> 16)) >> 8) / 16777216f;
                }
                float Angle(AvfxTag a, AvfxTag b, uint lane) =>
                    float.Lerp(simple.Scalar(a), simple.Scalar(b), Unit(lane));
                int Whole(AvfxTag key, uint lane) =>
                    (int)(Unit(lane) * (1 + Math.Clamp(simple.Int(key), 0, 65535)));
                float age =
                    now
                    - sprite.Born
                    - slot / groupSize / per * interval
                    - Whole(AvfxTag.CreateIntervalRandom, 0);
                if (age < 0)
                    continue;
                float life = (float)lifetime + Whole(AvfxTag.CreateLifeRandom, 1);
                if (life > 0 && age >= life)
                {
                    if (simple.Int(AvfxTag.CreateNewAfterDelete) == 0)
                        continue;
                    age %= life;
                }
                int heading = simple.Int(AvfxTag.InjectionDirectionType);
                float theta = Unit(6) * MathF.Tau;
                float h =
                    heading == 0
                        ? 1 - 2 * Unit(5)
                        : float.Lerp(
                            MathF.Cos(simple.Scalar(AvfxTag.InjectionRadialDir0)),
                            MathF.Cos(simple.Scalar(AvfxTag.InjectionRadialDir1)),
                            Unit(5)
                        );
                float radius = MathF.Sqrt(Math.Max(0, 1 - h * h));
                var dir = heading switch
                {
                    0 or 1 => new Vector3(MathF.Sin(theta) * radius, h, MathF.Cos(theta) * radius),
                    2 => Vector3.UnitX,
                    3 => Vector3.UnitY,
                    4 => Vector3.UnitZ,
                    _ => Vector3.Zero,
                };
                var speed = Angle(AvfxTag.VelMin, AvfxTag.VelMax, 10);
                var origin =
                    simple.Int(AvfxTag.InjectionPositionType) != 0
                        ? Vector3.Zero
                        : new Vector3(
                            (2 * Unit(7) - 1) * simple.Scalar(AvfxTag.CreateAreaX),
                            (2 * Unit(8) - 1) * simple.Scalar(AvfxTag.CreateAreaY),
                            (2 * Unit(9) - 1) * simple.Scalar(AvfxTag.CreateAreaZ)
                        );
                if (sprite.Injection is { Length: > 0 } source)
                    origin += source[slot % source.Length];
                float Travel(AvfxTag axis, float v)
                {
                    float retain = Math.Clamp(
                        simple.Scalar(AvfxTag.SimpleRetentionPrefix.WithSuffix(axis), 1),
                        0,
                        1
                    );
                    float distance =
                        retain > .99999f ? age : (1 - MathF.Pow(retain, age)) / (1 - retain);
                    return v * speed * distance
                        + simple.Scalar(AvfxTag.SimpleGravityPrefix.WithSuffix(axis))
                            * age
                            * age
                            * .5f;
                }
                var center =
                    transform.Translation
                    + Vector3.TransformNormal(
                        origin
                            + new Vector3(
                                Travel(AvfxTag.AxisX, dir.X),
                                Travel(AvfxTag.AxisY, dir.Y),
                                Travel(AvfxTag.AxisZ, dir.Z)
                            ),
                        placementMatrix
                    );
                float along =
                    lifetime > 0
                        ? MathF.Pow(age / lifetime, simple.Scalar(AvfxTag.ScaleCurve, 1))
                        : 0;
                if (!float.IsFinite(along))
                    continue;
                float randomX = float.Lerp(
                    simple.Scalar(AvfxTag.ScaleRandX0, 1),
                    simple.Scalar(AvfxTag.ScaleRandX1, 1),
                    Unit(3)
                );
                float randomY =
                    simple.Int(AvfxTag.ScaleRandomLink) != 0
                        ? randomX
                        : float.Lerp(
                            simple.Scalar(AvfxTag.ScaleRandY0, 1),
                            simple.Scalar(AvfxTag.ScaleRandY1, 1),
                            Unit(4)
                        );
                float sizeX =
                    float.Lerp(
                        simple.Scalar(AvfxTag.ScaleXStart, 1),
                        simple.Scalar(AvfxTag.ScaleXEnd, 1),
                        along
                    )
                    * randomX
                    * widthScale;
                float sizeY =
                    float.Lerp(
                        simple.Scalar(AvfxTag.ScaleYStart, 1),
                        simple.Scalar(AvfxTag.ScaleYEnd, 1),
                        along
                    )
                    * randomY
                    * heightScale;
                float roll =
                    simple.Scalar(AvfxTag.RotZStart)
                    + simple.Scalar(AvfxTag.RotZBase) * (2 * Unit(13) - 1)
                    + age
                        * (
                            simple.Scalar(AvfxTag.RotZAdd)
                            + simple.Scalar(AvfxTag.RotZVel) * (2 * Unit(16) - 1)
                        );
                var (sin, cos) = MathF.SinCos(roll);
                var x = (right * cos + up * sin) * sizeX;
                var y = (up * cos - right * sin) * sizeY;
                if (type == AvfxParticleKind.Powder)
                {
                    var ax = Vector3.TransformNormal(Vector3.UnitX, transform);
                    var ay = Vector3.TransformNormal(Vector3.UnitY, transform);
                    if (ax.LengthSquared() > 1e-9f && ay.LengthSquared() > 1e-9f)
                    {
                        ax = Vector3.Normalize(ax);
                        ay = Vector3.Normalize(ay);
                        var az = Vector3.Cross(ax, ay);
                        float Tilt(AvfxTag axis, uint lane) =>
                            simple.Scalar(AvfxTag.RotationStartPrefix.WithSuffix(axis))
                            + simple.Scalar(AvfxTag.RotationBasePrefix.WithSuffix(axis))
                                * (2 * Unit(lane) - 1)
                            + age
                                * (
                                    simple.Scalar(AvfxTag.RotationAddPrefix.WithSuffix(axis))
                                    + simple.Scalar(AvfxTag.RotationVelocityPrefix.WithSuffix(axis))
                                        * (2 * Unit(lane + 3) - 1)
                                );
                        var turn = Matrix4x4.CreateFromYawPitchRoll(
                            Tilt(AvfxTag.AxisY, 12),
                            Tilt(AvfxTag.AxisX, 11),
                            roll
                        );
                        x = (ax * turn.M11 + ay * turn.M12 + az * turn.M13) * sizeX;
                        y = (ax * turn.M21 + ay * turn.M22 + az * turn.M23) * sizeY;
                    }
                }
                if (type == AvfxParticleKind.Line)
                {
                    var axis = Vector3.TransformNormal(dir, placementMatrix);
                    if (axis.LengthSquared() < 1e-9f)
                        continue;
                    float lengthScale = axis.Length();
                    axis /= lengthScale;
                    var span = Vector3.Cross(axis, view);
                    x =
                        (span.LengthSquared() < 1e-9f ? right : Vector3.Normalize(span))
                        * (sizeX * .5f);
                    y =
                        axis
                        * Angle(AvfxTag.LineLengthMin, AvfxTag.LineLengthMax, 18)
                        * (.5f * lengthScale);
                }
                var color = simple.SimpleColor(age);
                // Each child has its own flipbook clock, independent of the emitter.
                int frame =
                    (step > 0 ? (int)(age / step) : 0)
                    + (int)((long)(Unit(2) * (randomStart + 1)) % cells);
                if (loops > 0 && frame / cells >= loops)
                    continue;
                int cell = loops < 0 && frame / cells >= -(long)loops ? cells - 1 : frame % cells;
                if (simple.Int(AvfxTag.UvReverse) != 0 && Unit(17) >= .5f)
                    x = -x;
                var lo = new Vector2(cell % columns, cell / columns) * cellSize;
                var hi = lo + cellSize;
                Emit(center - x + y, lo, color, true);
                Emit(center + x + y, new(hi.X, lo.Y), color, true);
                Emit(center + x - y, hi, color, true);
                Emit(center - x + y, lo, color, true);
                Emit(center + x - y, hi, color, true);
                Emit(center - x - y, new(lo.X, hi.Y), color, true);
            }
        }
        void EmitRibbon()
        {
            float length = block?.Value(AvfxTag.Length, particleFrame, 1) ?? 1;
            float width =
                block?.Value(
                    type == AvfxParticleKind.Laser ? AvfxTag.LaserWidth : AvfxTag.LineWidth,
                    particleFrame,
                    type == AvfxParticleKind.Line ? .05f : 1
                ) ?? 1;
            var span = Vector3.TransformNormal(Vector3.UnitX, transform) * (.5f * width);
            var axis = Vector3.TransformNormal(Vector3.UnitY, transform) * length;
            bool trail =
                type == AvfxParticleKind.Polyline && block?.Int(AvfxTag.LineCreationType) == 1;
            float history = Math.Min(particleFrame, segments);
            Vector3 Center(float u) =>
                trail
                    ? Pose(
                        sprite,
                        particleFrame - history * u,
                        camera,
                        placement,
                        actor
                    ).Translation
                    : transform.Translation + axis * u;
            var viewAxis = Vector3.TransformNormal(Vector3.UnitZ, Matrix4x4.Transpose(camera));
            var startColor = block?.Tint(particleFrame, AvfxTag.BeginColor) ?? Vector4.One;
            var endColor = block?.Tint(particleFrame, AvfxTag.EndColor) ?? Vector4.One;
            var midColor =
                block?.Get(AvfxTag.CenterColor) != null
                    ? block.Tint(particleFrame, AvfxTag.CenterColor)
                    : Vector4.Lerp(startColor, endColor, .5f);
            Vector4 Shade(float u) =>
                u < .5f
                    ? Vector4.Lerp(startColor, midColor, 2 * u)
                    : Vector4.Lerp(midColor, endColor, 2 * u - 1);
            (Vector3 Left, Vector3 Right) Section(float u)
            {
                var center = Center(u);
                if (trail && block?.Int(AvfxTag.NotBillboard) == 0)
                {
                    var tangent =
                        Center(Math.Min(1, u + 1f / segments))
                        - Center(Math.Max(0, u - 1f / segments));
                    var cross = Vector3.Cross(tangent, viewAxis);
                    if (cross.LengthSquared() > 1e-10f)
                        span = Vector3.Normalize(cross) * span.Length();
                }
                float taper = 1;
                if (type == AvfxParticleKind.Polyline && block != null)
                {
                    float mid = block.Value(AvfxTag.WidthCenter, particleFrame, 1);
                    taper =
                        u < .5f
                            ? float.Lerp(
                                block.Value(AvfxTag.LineWidthBegin, particleFrame, 1),
                                mid,
                                u * 2
                            )
                            : float.Lerp(
                                mid,
                                block.Value(AvfxTag.LineWidthEnd, particleFrame, 1),
                                u * 2 - 1
                            );
                }
                return (center - span * taper, center + span * taper);
            }
            var a = Section(0);
            for (int i = 1; i <= segments; i++)
            {
                float u = (i - 1f) / segments,
                    v = (float)i / segments;
                var b = Section(v);
                Emit(a.Left, new(0, u), Shade(u), true);
                Emit(a.Right, new(1, u), Shade(u), true);
                Emit(b.Right, new(1, v), Shade(v), true);
                Emit(a.Left, new(0, u), Shade(u), true);
                Emit(b.Right, new(1, v), Shade(v), true);
                Emit(b.Left, new(0, v), Shade(v), true);
                a = b;
            }
        }
        void EmitPolygon()
        {
            void Edge(int i)
            {
                float angle = MathF.Tau * i / sides;
                float x = .5f * MathF.Cos(angle),
                    y = .5f * MathF.Sin(angle);
                Emit(new(x, y, 0), new(.5f + x, .5f - y), Vector4.One);
            }
            for (int i = 0; i < sides; i++)
            {
                Emit(Vector3.Zero, new(.5f), Vector4.One);
                Edge(i);
                Edge(i + 1);
            }
        }
        void EmitRing()
        {
            float Curve(AvfxTag key, float fallback = 0) =>
                block?.Value(key, particleFrame, fallback) ?? fallback;
            float angle = Curve(AvfxTag.Angle, MathF.Tau),
                r = Curve(AvfxTag.RadiusBegin, .5f),
                w = Curve(AvfxTag.DiscWidthBegin, Curve(AvfxTag.DiscWidth, r));
            float endR = Curve(AvfxTag.RadiusEnd, r),
                endW = Curve(AvfxTag.DiscWidthEnd, w);
            var innerColor = block?.Tint(particleFrame, AvfxTag.InnerEdgeColor) ?? Vector4.One;
            var outerColor = block?.Tint(particleFrame, AvfxTag.OuterEdgeColor) ?? Vector4.One;
            void Point(float u, bool outer)
            {
                var radius = float.Lerp(r, endR, u) - (outer ? 0 : float.Lerp(w, endW, u));
                float y = outer
                    ? float.Lerp(Curve(AvfxTag.HeightBeginOuter), Curve(AvfxTag.HeightEndOuter), u)
                    : float.Lerp(Curve(AvfxTag.HeightBeginInner), Curve(AvfxTag.HeightEndInner), u);
                Emit(
                    new(MathF.Sin(angle * u) * radius, y, MathF.Cos(angle * u) * radius),
                    new(u, outer ? 0 : 1),
                    outer ? outerColor : innerColor
                );
            }
            for (int i = 0; i < steps; i++)
            {
                float a = (float)i / steps,
                    b = (float)(i + 1) / steps;
                Point(a, false);
                Point(a, true);
                Point(b, true);
                Point(a, false);
                Point(b, true);
                Point(b, false);
            }
        }
        void EmitBillboard()
        {
            void Blade(Vector3 right)
            {
                void Corner(float x, float y) =>
                    Emit(
                        right * (x - .5f) + Vector3.UnitY * (.5f - y),
                        quadrant
                            ? new(
                                float.Lerp(
                                    .5f / sprite.Texture.Width,
                                    1 - .5f / sprite.Texture.Width,
                                    1 - Math.Abs(x * 2 - 1)
                                ),
                                float.Lerp(
                                    .5f / sprite.Texture.Height,
                                    1 - .5f / sprite.Texture.Height,
                                    1 - Math.Abs(y * 2 - 1)
                                )
                            )
                            : new(x, y),
                        Vector4.One
                    );
                float step = quadrant ? .5f : 1;
                for (float x = 0; x < 1; x += step)
                for (float y = 0; y < 1; y += step)
                {
                    Corner(x, y);
                    Corner(x + step, y);
                    Corner(x + step, y + step);
                    Corner(x, y);
                    Corner(x + step, y + step);
                    Corner(x, y + step);
                }
            }
            Blade(Vector3.UnitX);
            if (type == AvfxParticleKind.Windmill)
                Blade(Vector3.UnitZ);
        }
    }

    private static bool UsesQuadrantMask(Sprite sprite, AvfxParticleKind type)
    {
        // Windmill glow masks may contain just one quadrant, with their
        // peak at the final texel. Reflect around the center of each blade.
        // Additive and screen layers also store the mask in RGB with opaque alpha.
        var pixels = sprite.Texture.Bgra;
        bool rgbMask =
            (sprite.Particle.Int(AvfxTag.DrawModeType) & 7) is 2 or 3 or 4
            && pixels[3] == 255
            && pixels[^1] == 255;
        int Coverage(int i) =>
            rgbMask ? Math.Max(pixels[i], Math.Max(pixels[i + 1], pixels[i + 2])) : pixels[i + 3];
        int peak = Coverage(pixels.Length - 4);
        return type == AvfxParticleKind.Windmill
            && sprite.Texture.Width > 1
            && sprite.Texture.Height > 1
            && peak > 128
            && Coverage(0) < 10
            && Coverage(4 * (sprite.Texture.Width - 1)) < peak / 2
            && Coverage(pixels.Length - 4 * sprite.Texture.Width) < peak / 2
            && Coverage(
                4 * ((sprite.Texture.Height / 2) * sprite.Texture.Width + sprite.Texture.Width / 2)
            )
                < peak / 2;
    }
}
