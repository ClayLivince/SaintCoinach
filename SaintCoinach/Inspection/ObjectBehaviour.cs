#nullable enable
using System.Collections.Generic;
using System.Linq;

namespace SaintCoinach.Inspection;

/// <summary>Weather-specific OBSB keys for one placed object or shared group.</summary>
public sealed class ObjectBehaviour
{
    #region Fields
    private readonly Dictionary<uint, WeatherProfile> profiles = [];
    readonly HashSet<EnvironmentData.ObjectVisibility> transitions = new(
        ReferenceEqualityComparer.Instance
    );
    #endregion
    #region Properties
    public string Path { get; }
    #endregion

    public ObjectBehaviour(string path, EnvironmentFile file)
    {
        Path = path;
        foreach (var profile in file.Weather)
        {
            if (!profiles.TryAdd(profile.Id, profile))
                continue;
            var keys = profile
                .Sets.FirstOrDefault(set => set.Kind == EnvironmentKind.ObjectVisibility)
                ?.Keys;
            if (keys == null)
                continue;
            var steps = keys.OrderBy(key => key.Time)
                .Select(key => key.Values)
                .OfType<EnvironmentData.ObjectVisibility>()
                .ToArray();
            for (int index = 0; index < steps.Length; index++)
                if (
                    steps[index].TransitionDurationCentiseconds > 0
                    && steps[index].Visible
                        != steps[(index + steps.Length - 1) % steps.Length].Visible
                )
                    transitions.Add(steps[index]);
        }
    }

    // A visibility key changes geometry immediately. Lamp and particle intensity
    // may ramp over its authored transition, including the interval across midnight.
    public float Intensity(uint weather, float daySeconds)
    {
        if (!profiles.TryGetValue(weather, out var profile))
            return 1;
        var sample = profile.Sample<EnvironmentData.ObjectVisibility>(
            EnvironmentKind.ObjectVisibility,
            daySeconds
        );
        if (sample == null)
            return 1;
        var key = sample.Before;
        if (!transitions.Contains(key))
            return key.Visible ? 1 : 0;
        float progress = System.Math.Clamp(
            sample.ElapsedSeconds * 100 / key.TransitionDurationCentiseconds,
            0,
            1
        );
        return key.Visible ? progress : 1 - progress;
    }

    public bool IsVisible(uint weather, float daySeconds)
    {
        if (!profiles.TryGetValue(weather, out var profile))
            return true;
        // Visibility is a step, and the key before midnight carries over to the next day.
        return profile
                .Sample<EnvironmentData.ObjectVisibility>(
                    EnvironmentKind.ObjectVisibility,
                    daySeconds
                )
                ?.Before.Visible
            ?? true;
    }
}
