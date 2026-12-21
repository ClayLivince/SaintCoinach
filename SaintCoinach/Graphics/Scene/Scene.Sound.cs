#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using SaintCoinach.Inspection;
using SaintCoinach.Sound;

namespace SaintCoinach.Graphics.Scene;

using Vector3 = System.Numerics.Vector3;

public sealed partial class Scene
{
    private ScenePoint[]? soundPoints;

    public AmbienceMixer CreateAmbienceMixer() =>
        new(worldPacks ?? throw new InvalidOperationException("No map loaded."));

    public AmbientSource[] SampleSounds(Atmosphere? sky, Vector3 listener, Vector3 right)
    {
        var profiles = SoundEnvironment?.Weather;
        var profile =
            profiles?.FirstOrDefault(item => item.Id == sky?.WeatherId)
            ?? profiles?.FirstOrDefault();
        var paths = profile
            ?.Sample<EnvironmentData.AmbientSoundPaths>(
                EnvironmentKind.AmbientSoundPaths,
                sky?.DaySeconds ?? 43200
            )
            ?.Before;
        var result = new List<AmbientSource>();
        if (paths?.BackgroundLoop is { Length: > 0 } background)
            result.Add(new(background, .38f, 0));

        soundPoints ??= points
            .Where(point =>
                point.Sound?.AssetPath is { Length: > 0 }
                && point.Sound.Parameters?.AutoPlay != false
            )
            .ToArray();
        var loudest = new Dictionary<string, AmbientSource>(StringComparer.OrdinalIgnoreCase);
        foreach (var point in soundPoints)
        {
            if (sky != null && point.Behaviour?.IsVisible(sky.WeatherId, sky.DaySeconds) == false)
                continue;
            var sound = point.Sound!;
            var bounds = sound.Attenuation;
            var offset = point.Position - listener;
            float distance = offset.Length();
            float inner = Math.Max(0, bounds?.InnerRadius ?? 0);
            float outer = bounds?.OuterRadius ?? 40;
            if (outer <= inner || distance >= outer)
                continue;
            float fade = 1 - Math.Clamp((distance - inner) / (outer - inner), 0, 1);
            float volume = .42f * fade * Math.Clamp(bounds?.VolumeA ?? 1, 0, 1);
            float pan = Math.Clamp(Vector3.Dot(offset, right) / Math.Max(1, distance), -1, 1);
            if (!(volume > .001f) || !float.IsFinite(pan))
                continue;
            var path = sound.AssetPath!;
            if (!loudest.TryGetValue(path, out var previous) || previous.Gain < volume)
                loudest[path] = new(path, volume, pan);
        }
        result.AddRange(loudest.Values.OrderByDescending(source => source.Gain).Take(3));
        return result.ToArray();
    }
}
