#nullable enable
using System.Collections.Generic;
using System.Numerics;
using SaintCoinach.Imaging;
using SaintCoinach.Inspection;

namespace SaintCoinach.Graphics.Effect;

using Vector2 = System.Numerics.Vector2;

public readonly record struct ParticleFilter(int Index, bool Solo)
{
    public bool Includes(int index) => (Index == index) == Solo;
}

public sealed record ParticleTrace(
    int Index,
    int EmitterOffset,
    int ParticleOffset,
    AvfxParticleKind Kind,
    float Born,
    float Frame,
    float Lifetime,
    Matrix4x4 Transform,
    Matrix3x2 TextureTransform,
    string? TexturePath,
    string? SecondaryPath,
    string? DistortionPath,
    Vector2 MinimumUv,
    Vector2 MaximumUv,
    int DrawMode,
    bool DepthTest,
    bool DepthWrite,
    int FirstVertex,
    int VertexCount
);

public sealed partial class Effect
{
    #region Fields

    private readonly Dictionary<Pixels, string> texturePaths = new(
        ReferenceEqualityComparer.Instance
    );

    #endregion

    #region Properties

    public string? SourcePath { get; init; }

    #endregion

    private ParticleTrace DescribeParticle(
        Sprite sprite,
        int index,
        float frame,
        Matrix4x4 transform,
        Matrix3x2 textureTransform,
        Draw draw
    )
    {
        var minimum = new Vector2(float.PositiveInfinity);
        var maximum = new Vector2(float.NegativeInfinity);
        for (int vertex = draw.First; vertex < draw.First + draw.Count; vertex++)
        {
            int offset = vertex * FloatsPerVertex + 6;
            var uv = new Vector2(stream[offset], stream[offset + 1]);
            minimum = Vector2.Min(minimum, uv);
            maximum = Vector2.Max(maximum, uv);
        }
        string? PathFor(Pixels? image) =>
            image == null ? null : texturePaths.GetValueOrDefault(image);
        return new(
            index,
            sprite.Emitter.Offset,
            sprite.Particle.Offset,
            sprite.Particle.ParticleKind,
            sprite.Born,
            frame,
            sprite.Life + sprite.Hold,
            transform,
            textureTransform,
            PathFor(sprite.Texture),
            PathFor(sprite.Second),
            PathFor(sprite.Distortion),
            minimum,
            maximum,
            draw.Mode,
            draw.Depth,
            draw.Write,
            draw.First,
            draw.Count
        );
    }
}
