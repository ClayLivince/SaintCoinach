#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Numerics;

namespace SaintCoinach.Graphics.Preview;

using Vector3 = System.Numerics.Vector3;
using Vector4 = System.Numerics.Vector4;

// Decode one block at a time. Control points are shared across all samples in it.
sealed class Spline(Havok.Compressed animation) : IAnimationSampler
{
    #region Fields

    readonly byte[] data =
        animation.Data.Length > 0
            ? animation.Data
            : throw new InvalidDataException("Missing spline data");
    int pos,
        last = -1;

    #endregion
    #region Properties

    public float Duration => animation.Duration;

    #endregion

    record Curve(byte[] Knots, int Degree, Vector4[] Points)
    {
        public Vector4 Sample(float frame)
        {
            if (Points.Length == 1)
                return Points[0];
            int span = Degree;
            while (span + 1 < Points.Length && Knots[span + 1] <= frame)
                span++;
            Span<Vector4> tmp = stackalloc Vector4[5];
            for (int i = 0; i <= Degree; i++)
                tmp[i] = Points[span - Degree + i];
            for (int r = 1; r <= Degree; r++)
            for (int i = Degree; i >= r; i--)
            {
                int k = span - Degree + i;
                int range = Knots[k + Degree - r + 1] - Knots[k];
                float t = range == 0 ? 0 : Math.Clamp((frame - Knots[k]) / range, 0, 1);
                tmp[i] = Vector4.Lerp(tmp[i - 1], tmp[i], t);
            }
            return tmp[Degree];
        }
    }

    (Curve T, Curve R, Curve S)[] tracks = [];
    int limit;

    int Take(int n)
    {
        if (pos < 0 || n < 0 || pos > limit - n)
            throw new InvalidDataException("Truncated spline block");
        pos += n;
        return pos - n;
    }

    int Byte() => data[Take(1)];

    int Word() => Byte() | (Byte() << 8);

    float Real() => BitConverter.ToSingle(data, Take(4));

    void Align(int n = 4) => pos = (pos + n - 1) & -n;

    Curve Header(bool dynamic, int alignment)
    {
        int count = dynamic ? Word() + 1 : 1,
            degree = dynamic ? Byte() : 0;
        if (count > 256 || degree > 4 || degree >= count)
            throw new InvalidDataException($"Spline at {pos:X}");
        int size = dynamic ? count + degree + 1 : 0;
        var knots = data.AsSpan(Take(size), size).ToArray();
        Align(alignment);
        return new(knots, degree, new Vector4[count]);
    }

    Curve VectorTrack(int mask, int encoding, Vector4 value)
    {
        var curve = Header((mask & 112) != 0, 4);
        Vector4 lo = default,
            range = default;
        for (int k = 0; k < 3; k++)
        {
            if ((mask & (16 << k)) != 0)
            {
                lo[k] = Real();
                range[k] = Real() - lo[k];
            }
            else if ((mask & (1 << k)) != 0)
                value[k] = Real();
        }
        for (int i = 0; i < curve.Points.Length; i++)
        {
            for (int k = 0; k < 3; k++)
                if ((mask & (16 << k)) != 0)
                    value[k] = lo[k] + range[k] * (encoding == 0 ? Byte() / 255f : Word() / 65535f);
            curve.Points[i] = value;
        }
        Align();
        return curve;
    }

    Curve Rotation(int mask, int encoding)
    {
        var curve = Header(
            (mask & 240) != 0,
            encoding switch
            {
                1 => 1,
                2 => 2,
                _ => 4,
            }
        );
        for (int i = 0; i < curve.Points.Length; i++)
            curve.Points[i] =
                mask == 0
                    ? Vector4.UnitW
                    : encoding switch
                    {
                        0 => Polar(),
                        1 or 2 => Smallest(encoding),
                        5 => new(Real(), Real(), Real(), Real()),
                        _ => throw new NotSupportedException($"Rotation quantization {encoding}"),
                    };
        Align();
        return curve;
    }

    Vector4 Smallest(int encoding)
    {
        int index,
            mid;
        bool negative;
        Span<int> q = stackalloc int[3];
        if (encoding == 2)
        {
            int x = Word(),
                y = Word(),
                z = Word();
            index = (x >> 15) | ((y >> 14) & 2);
            negative = z >= 32768;
            mid = 16383;
            q[0] = x & 32767;
            q[1] = y & 32767;
            q[2] = z & 32767;
        }
        else
        {
            long bits = (long)(uint)(Word() | (Word() << 16)) | ((long)Byte() << 32);
            index = (int)(bits >> 36) & 3;
            negative = (bits & (1L << 38)) != 0;
            mid = 2047;
            for (int i = 0; i < 3; i++)
                q[i] = (int)(bits >> (12 * i)) & 4095;
        }
        Vector4 result = default;
        for (int i = 0, j = 0; i < 4; i++)
            if (i != index)
                result[i] = (q[j++] - mid) * (.70710678f / mid);
        result[index] = (negative ? -1 : 1) * MathF.Sqrt(Math.Max(0, 1 - result.LengthSquared()));
        return result;
    }

    Vector4 Polar()
    {
        uint bits = (uint)(Word() | (Word() << 16));
        int code = (int)(bits & 0x3ffff),
            ring = (int)Math.Sqrt(code);
        float phi = ring * (MathF.PI / 1022),
            theta = ring == 0 ? 0 : (code - ring * ring) * MathF.PI / (4 * ring);
        float r = ((bits >> 18) & 1023) / 1023f,
            w = 1 - r * r,
            s = MathF.Sqrt(1 - w * w);
        var v = new Vector4(
            s * MathF.Sin(phi) * MathF.Cos(theta),
            s * MathF.Sin(phi) * MathF.Sin(theta),
            s * MathF.Cos(phi),
            w
        );
        for (int i = 0; i < 4; i++)
            if ((bits & (1u << (28 + i))) != 0)
                v[i] = -v[i];
        return v;
    }

    void Load(int block)
    {
        int[] offsets = animation.BlockOffsets;
        int start = offsets[block],
            n = animation.NumberOfTransformTracks;
        int floats = animation.NumberOfFloatTracks;
        limit = block + 1 < offsets.Length ? offsets[block + 1] : data.Length;
        if (n is < 0 or > 4096 || floats < 0 || limit > data.Length || start < 0 || start > limit)
            throw new InvalidDataException("Invalid spline block bounds");
        last = -1;
        pos = start;
        Take(n * 4);
        Take(floats);
        Align();
        tracks = new (Curve, Curve, Curve)[n];
        for (int i = 0; i < n; i++)
        {
            int a = start + i * 4,
                q = data[a];
            tracks[i] = (
                VectorTrack(data[a + 1], q & 3, default),
                Rotation(data[a + 2], (q >> 2) & 15),
                VectorTrack(data[a + 3], q >> 6, Vector4.One)
            );
        }
        var ends = animation.FloatBlockOffsets;
        if (pos > limit || block < ends.Length && pos - start != ends[block])
            throw new InvalidDataException($"Spline block {block} length {pos - start}");
        last = block;
    }

    public void Sample(float time, Action<int, Vector3, Quaternion, Vector3> apply)
    {
        int count = animation.BlockOffsets.Length;
        if (count == 0 || !float.IsFinite(time))
            throw new InvalidDataException("Invalid spline sample");
        float step = animation.FrameDuration;
        float global =
            step > 0 ? Math.Clamp(time / step, 0, Math.Max(0, animation.NumFrames - 1)) : 0;
        int span = Math.Max(1, animation.MaxFramesPerBlock - 1);
        int block = Math.Min((int)global / span, count - 1);
        if (last != block)
            Load(block);
        float frame = global - block * span;
        for (int i = 0; i < tracks.Length; i++)
        {
            var (t, r, s) = tracks[i];
            var a = t.Sample(frame);
            var b = r.Sample(frame);
            var c = s.Sample(frame);
            var q = Quaternion.Normalize(new Quaternion(b.X, b.Y, b.Z, b.W));
            if (!float.IsFinite(q.W + a.LengthSquared() + c.LengthSquared()))
                throw new InvalidDataException("Invalid pose");
            apply(i, new(a.X, a.Y, a.Z), q, new(c.X, c.Y, c.Z));
        }
    }
}
