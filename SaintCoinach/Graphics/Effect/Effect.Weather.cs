#nullable enable
using System;
using System.Linq;
using System.Numerics;
using SaintCoinach.Imaging;
using SaintCoinach.Inspection;

namespace SaintCoinach.Graphics.Effect;

using Vector2 = System.Numerics.Vector2;
using Vector3 = System.Numerics.Vector3;
using Vector4 = System.Numerics.Vector4;

public sealed record Precipitation(
    bool Snow,
    float Density,
    float Weight,
    float Spread,
    float Frequency,
    Vector4 Color,
    bool Estimated
)
{
    internal static Precipitation? Read(WeatherProfile profile, float seconds, bool snow)
    {
        var sample = profile.Sample<EnvironmentData.Precipitation>(
            snow ? EnvironmentKind.Snow : EnvironmentKind.Rain,
            seconds
        );
        var density = sample?.Scalar(k => k.Density) ?? 0;
        if (density > 0 && float.IsFinite(density))
            return new(
                snow,
                Math.Min(1.5f, density),
                sample!.Scalar(k => k.Weight),
                sample.Scalar(k => k.OscillationSpread),
                sample.Scalar(k => k.OscillationFrequency),
                sample.Color(k => k.Color),
                false
            );
        // Some optional profiles contain only an empty channel. Do not fill a
        // deliberate lull in an animated profile, or replace non-weather motes.
        if (
            sample != null
            && (
                sample.Color(k => k.Color).W > 0
                || profile.Sets.Any(s =>
                    s.Kind == (snow ? EnvironmentKind.Snow : EnvironmentKind.Rain)
                    && s.Keys.Any(k => k.Values is EnvironmentData.Precipitation { Density: > 0 })
                )
            )
        )
            return null;
        if (snow && profile.Id is 15 or 16)
            return new(
                true,
                profile.Id == 15 ? .4f : .95f,
                1,
                .55f,
                1.25f,
                new(.9f, .95f, 1, .8f),
                true
            );
        if (!snow && profile.Id is 7 or 8 or 10)
            return new(
                false,
                profile.Id == 7 ? .45f : .9f,
                12,
                .3f,
                1,
                new(.72f, .84f, 1, .5f),
                true
            );
        return null;
    }
}

public sealed partial class Effect
{
    #region Fields

    Precipitation? weatherParticles;
    Vector3 weatherEye,
        weatherWind;
    static readonly Lazy<Pixels> flake = new(() => Mask(true)),
        drop = new(() => Mask(false));

    #endregion

    static Pixels Mask(bool snow)
    {
        var bytes = new byte[32 * 32 * 4];
        for (int i = 0; i < 1024; i++)
        {
            float x = (i % 32 - 15.5f) / 16,
                y = (i / 32 - 15.5f) / 16;
            float coverage = snow
                ? Math.Clamp(1 - x * x - y * y, 0, 1)
                : Math.Clamp(1 - 1.4f * Math.Abs(x), 0, 1) * (1 - y * y);
            bytes[4 * i] = bytes[4 * i + 1] = bytes[4 * i + 2] = 255;
            bytes[4 * i + 3] = (byte)(coverage * 255);
        }
        return new(32, 32, bytes);
    }

    Effect()
    {
        Summary = "Weather particles";
        Duration = float.PositiveInfinity;
    }

    public static Effect Weather() => new();

    public void SetWeather(Precipitation weather, Vector3 eye, Vector4 wind)
    {
        weatherParticles = weather;
        weatherEye = eye;
        weatherWind = new(wind.X, 0, wind.Y);
    }

    void BuildWeather(Precipitation weather, float seconds, Matrix4x4 camera)
    {
        // Wrap a fixed, world-anchored distribution around the camera. Moving
        // through it or seeking in time must not reseed the whole volume.
        bool snow = weather.Snow;
        int count = (int)Math.Clamp(weather.Density * 15000, 0, 24000);
        if (stream.Length < count * 60)
            Array.Resize(ref stream, count * 60);
        var inverse = Matrix4x4.Transpose(camera);
        var right = Vector3.TransformNormal(Vector3.UnitX, inverse);
        var up = Vector3.TransformNormal(Vector3.UnitY, inverse);
        var forward = Vector3.TransformNormal(-Vector3.UnitZ, inverse);
        float speed =
            weather.Weight != 0 ? Math.Clamp(weather.Weight, -20, 30)
            : snow ? 1
            : 12;
        float frequency = weather.Frequency > 0 ? weather.Frequency : 1;
        uint seed = 0x31415926;
        float Unit()
        {
            seed = unchecked(seed * 1664525 + 1013904223);
            return (seed >> 8) * (1f / 16777216);
        }
        static float Wrap(float x) => x - 32 * MathF.Floor((x + 16) / 32);
        var color = weather.Color;
        void Vertex(Vector3 p, float u, float v, float alpha)
        {
            stream[Used++] = p.X;
            stream[Used++] = p.Y;
            stream[Used++] = p.Z;
            stream[Used++] = color.X;
            stream[Used++] = color.Y;
            stream[Used++] = color.Z;
            stream[Used++] = u;
            stream[Used++] = v;
            stream[Used++] = alpha;
            stream[Used++] = 0;
        }
        for (int i = 0; i < count; i++)
        {
            var origin = new Vector3(Unit(), Unit(), Unit()) * 32;
            float size = .65f + .7f * Unit();
            var velocity = weatherWind * (snow ? .85f : .5f) - Vector3.UnitY * (speed * size);
            var delta = origin + velocity * seconds - weatherEye;
            if (snow)
                delta +=
                    new Vector3(
                        MathF.Sin(seconds * frequency + origin.Z),
                        0,
                        MathF.Cos(seconds * frequency + origin.X)
                    ) * weather.Spread;
            delta = new(Wrap(delta.X), Wrap(delta.Y), Wrap(delta.Z));
            float depth = Vector3.Dot(delta, forward);
            if (depth < .4f || depth > 16 || Math.Abs(Vector3.Dot(delta, up)) > depth)
                continue;
            float alpha =
                color.W
                * Math.Clamp((16 - delta.Length()) * .25f, 0, 1)
                * Math.Min(1, depth - .35f);
            if (alpha < .005f)
                continue;
            var center = weatherEye + delta;
            var y = snow ? up * .027f * size : velocity * .012f;
            var axis = snow ? right : Vector3.Cross(forward, y);
            var x =
                (axis.LengthSquared() < 1e-8f ? right : Vector3.Normalize(axis))
                * (snow ? .027f : .009f)
                * size;
            Vertex(center - x - y, 0, 0, alpha);
            Vertex(center + x - y, 1, 0, alpha);
            Vertex(center + x + y, 1, 1, alpha);
            Vertex(center - x - y, 0, 0, alpha);
            Vertex(center + x + y, 1, 1, alpha);
            Vertex(center - x + y, 0, 1, alpha);
        }
        if (Used != 0)
            draws.Add(
                new(
                    (snow ? flake : drop).Value,
                    0,
                    Used / 10,
                    0,
                    true,
                    false,
                    null,
                    0,
                    false,
                    1,
                    1,
                    null,
                    Vector2.One,
                    default,
                    0,
                    0,
                    0,
                    0,
                    Vector2.One,
                    default,
                    default,
                    default
                )
            );
    }
}
