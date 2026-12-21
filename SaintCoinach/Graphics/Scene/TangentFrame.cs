#nullable enable
using System;
using System.Numerics;

namespace SaintCoinach.Graphics.Scene;

using Vector3 = System.Numerics.Vector3;

// The native MDL vertex stream stores signed directions in UNorm RGB and
// handedness in the fourth byte. Skin the directions without translating them.
public readonly record struct TangentFrame(Vector3 Binormal, Vector3 Tangent)
{
    #region Fields

    public const int AttributeStride = 7;
    private const int BinormalOffset = 3;
    private const int TangentOffset = 4;

    #endregion

    public static TangentFrame Read(uint[] attributes, int vertex)
    {
        int offset = AttributeStride * vertex;
        return new(
            Decode(attributes[offset + BinormalOffset]),
            Decode(attributes[offset + TangentOffset])
        );
    }

    public void Write(uint[] attributes, int vertex)
    {
        int offset = AttributeStride * vertex;
        Encode(ref attributes[offset + BinormalOffset], Binormal);
        Encode(ref attributes[offset + TangentOffset], Tangent);
    }

    public TangentFrame Orthogonalized(Vector3 normal)
    {
        if (normal.LengthSquared() < 1e-10f)
            return this;
        normal = Vector3.Normalize(normal);
        var binormal = Binormal - normal * Vector3.Dot(normal, Binormal);
        if (binormal.LengthSquared() < 1e-10f)
            binormal = Vector3.Cross(
                normal,
                Math.Abs(normal.Y) < .95f ? Vector3.UnitY : Vector3.UnitX
            );
        binormal = Vector3.Normalize(binormal);
        var tangent = Vector3.Cross(binormal, normal);
        return new(binormal, Vector3.Dot(tangent, Tangent) < 0 ? -tangent : tangent);
    }

    public TangentFrame Transform(Matrix4x4 matrix) =>
        new(Vector3.TransformNormal(Binormal, matrix), Vector3.TransformNormal(Tangent, matrix));

    public TangentFrame WeightedAdd(TangentFrame frame, float weight) =>
        new(Binormal + frame.Binormal * weight, Tangent + frame.Tangent * weight);

    private static Vector3 Decode(uint packed) =>
        new Vector3(packed & 255, (packed >> 8) & 255, (packed >> 16) & 255) / 127.5f - Vector3.One;

    private static void Encode(ref uint packed, Vector3 axis)
    {
        float length = axis.LengthSquared();
        if (!(length > 1e-10f) || !float.IsFinite(length))
            return;
        axis /= MathF.Sqrt(length);
        static uint Component(float value) => (uint)Math.Clamp((value + 1) * 127.5f + .5f, 0, 255);
        packed =
            (packed & 0xff000000)
            | Component(axis.X)
            | (Component(axis.Y) << 8)
            | (Component(axis.Z) << 16);
    }
}
