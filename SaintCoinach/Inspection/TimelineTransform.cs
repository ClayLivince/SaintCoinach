#nullable enable
using System;
using System.Collections.Generic;
using System.Numerics;

namespace SaintCoinach.Inspection;

// TMFC model transforms use degrees and leave channel 6 unused. SGB actors may
// provide the channels across several commands, with the first binding winning.
internal sealed class TimelineTransform
{
    #region Fields

    private readonly TimelineCurve?[] channels = new TimelineCurve?[10];

    #endregion

    #region Properties

    public bool HasChannels { get; private set; }

    #endregion

    public void Bind(IEnumerable<TimelineCurve> curves)
    {
        foreach (var curve in curves)
        {
            if (curve.Channel is not (>= 0 and <= 5 or >= 7 and <= 9))
                continue;
            channels[curve.Channel] ??= curve;
            HasChannels = true;
        }
    }

    public Matrix4x4 Sample(float frame)
    {
        float Component(int channel) => channels[channel]?.Sample(frame) ?? (channel >= 7 ? 1 : 0);
        Vector3 Triple(int first) =>
            new(Component(first), Component(first + 1), Component(first + 2));
        var rotation = Triple(3) * (MathF.PI / 180);
        return Matrix4x4.CreateScale(Triple(7))
            * Matrix4x4.CreateRotationX(rotation.X)
            * Matrix4x4.CreateRotationY(rotation.Y)
            * Matrix4x4.CreateRotationZ(rotation.Z)
            * Matrix4x4.CreateTranslation(Triple(0));
    }
}
