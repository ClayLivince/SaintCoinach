#nullable enable
using System;
using System.IO;
using System.Numerics;
using SaintCoinach.Inspection;

namespace SaintCoinach.Graphics.Preview;

using Vector3 = System.Numerics.Vector3;

internal interface IAnimationSampler
{
    float Duration { get; }
    void Sample(float time, Action<int, Vector3, Quaternion, Vector3> apply);
}

// hkaInterleavedUncompressedAnimation stores one QsTransform per track in frame order.
internal sealed class InterleavedAnimation : IAnimationSampler
{
    #region Fields

    readonly BonePose[] poses;
    readonly int tracks;

    #endregion
    #region Properties

    public int Frames => poses.Length / tracks;
    public float Duration { get; }

    #endregion

    public InterleavedAnimation(Havok.Interleaved animation, int count)
    {
        Duration = animation.Duration;
        tracks = count;
        var values = animation.Transforms;
        if (
            !float.IsFinite(Duration)
            || Duration < 0
            || tracks <= 0
            || values.Length == 0
            || values.Length % tracks != 0
        )
            throw new InvalidDataException("Invalid interleaved Havok frames");
        poses = new BonePose[values.Length];
        for (int i = 0; i < poses.Length; i++)
        {
            if (values[i] is not float[] a || a.Length != 12)
                throw new InvalidDataException("Invalid interleaved Havok transform");
            var r = Quaternion.Normalize(new Quaternion(a[4], a[5], a[6], a[7]));
            var t = new Vector3(a[0], a[1], a[2]);
            var s = new Vector3(a[8], a[9], a[10]);
            if (!float.IsFinite(r.W + t.LengthSquared() + s.LengthSquared()))
                throw new InvalidDataException("Invalid interleaved Havok pose");
            poses[i] = new(t, r, s);
        }
    }

    public void Sample(float time, Action<int, Vector3, Quaternion, Vector3> apply)
    {
        if (!float.IsFinite(time))
            throw new InvalidDataException("Invalid sample time");
        float frame = Duration > 0 ? Math.Clamp(time / Duration, 0, 1) * (Frames - 1) : 0;
        int left = (int)frame,
            right = Math.Min(left + 1, Frames - 1);
        float t = frame - left;
        for (int i = 0; i < tracks; i++)
        {
            var a = poses[left * tracks + i];
            var b = poses[right * tracks + i];
            apply(
                i,
                Vector3.Lerp(a.Translation, b.Translation, t),
                Quaternion.Slerp(a.Rotation, b.Rotation, t),
                Vector3.Lerp(a.Scale, b.Scale, t)
            );
        }
    }
}
