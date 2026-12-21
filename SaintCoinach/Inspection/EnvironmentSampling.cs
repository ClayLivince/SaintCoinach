#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace SaintCoinach.Inspection;

public sealed record EnvironmentSample<T>(T Before, T After, float Share)
    where T : EnvironmentData
{
    public float ElapsedSeconds { get; init; }

    public float Scalar(Func<T, float?> field, float fallback = 0)
    {
        if (field(Before) is not float a)
            return fallback;
        return field(After) is float b ? float.Lerp(a, b, Share) : a;
    }

    public Vector4 Color(Func<T, EnvironmentColor?> field)
    {
        static Vector4 Expand(EnvironmentColor color)
        {
            uint rgba = color.Rgba;
            return new Vector4(
                    (rgba & 255) * color.Intensity,
                    ((rgba >> 8) & 255) * color.Intensity,
                    ((rgba >> 16) & 255) * color.Intensity,
                    rgba >> 24
                ) / 255;
        }
        if (field(Before) is not EnvironmentColor a)
            return Vector4.Zero;
        return field(After) is EnvironmentColor b
            ? Vector4.Lerp(Expand(a), Expand(b), Share)
            : Expand(a);
    }
}

public static class EnvironmentSampling
{
    public static string? SkyPath(this WeatherProfile profile) =>
        profile.Parameter is > 0 and <= 65535
            ? $"bgcommon/nature/sky/texture/sky_{profile.Parameter:D3}.tex"
            : null;

    // Game time is expressed in seconds. Interpolate the closing interval across midnight.
    public static EnvironmentSample<T>? Sample<T>(
        this WeatherProfile weather,
        EnvironmentKind kind,
        float seconds
    )
        where T : EnvironmentData
    {
        const int day = 86400;
        if (!float.IsFinite(seconds))
            throw new ArgumentOutOfRangeException(nameof(seconds));
        var keys = weather.Sets.FirstOrDefault(s => s.Kind == kind)?.Keys;
        if (keys == null || keys.Length == 0)
            return null;
        float time = seconds % day;
        if (time < 0)
            time += day;
        EnvironmentKey? before = null,
            after = null,
            first = null,
            last = null;
        foreach (var key in keys)
        {
            if (!float.IsFinite(key.Time))
                continue;
            if (first == null || key.Time < first.Time)
                first = key;
            if (last == null || key.Time >= last.Time)
                last = key;
            if (key.Time <= time && (before == null || key.Time >= before.Time))
                before = key;
            if (key.Time > time && (after == null || key.Time < after.Time))
                after = key;
        }
        if (first == null || last == null)
            return null;
        float start = before?.Time ?? last.Time - day,
            end = after?.Time ?? first.Time + day;
        if (
            (before ?? last).Values is not T startValues
            || (after ?? first).Values is not T endValues
        )
            return null;
        return new EnvironmentSample<T>(
            startValues,
            endValues,
            end > start ? Math.Clamp((time - start) / (end - start), 0, 1) : 0
        )
        {
            ElapsedSeconds = time - start,
        };
    }
}
