#nullable enable
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using SaintCoinach.Graphics.Preview;

namespace SaintCoinach.Inspection;

public readonly record struct BonePose(Vector3 Translation, Quaternion Rotation, Vector3 Scale)
{
    public Matrix4x4 Matrix =>
        Matrix4x4.CreateScale(Scale)
        * Matrix4x4.CreateFromQuaternion(Rotation)
        * Matrix4x4.CreateTranslation(Translation);
}

public sealed record SkeletonRig(
    string Name,
    string[] Bones,
    int[] Parents,
    BonePose[] ReferencePose
)
{
    public Matrix4x4[] WorldPose()
    {
        var world = new Matrix4x4[Bones.Length];
        for (int j = 0; j < world.Length; j++)
            world[j] =
                Parents[j] < 0
                    ? ReferencePose[j].Matrix
                    : ReferencePose[j].Matrix * world[Parents[j]];
        return world;
    }
}

public sealed class AnimationBinding
{
    #region Properties

    internal IAnimationSampler Sampler { get; }
    public string Encoding { get; }
    public string Skeleton { get; }
    public int[] Bones { get; }
    public int BlendHint { get; }
    public int Frames { get; }
    public float Duration => Sampler.Duration;

    #endregion

    internal AnimationBinding(Havok.Binding binding, Havok.Animation animation)
    {
        Skeleton = binding.OriginalSkeletonName;
        BlendHint = binding.BlendHint;
        Frames = animation.NumFrames;
        int tracks = animation.NumberOfTransformTracks;
        if (tracks is < 0 or > 4096 || Frames < 0)
            throw new InvalidDataException("Invalid Havok track count");
        Bones = binding.TransformTrackToBoneIndices;
        if (Bones.Length == 0)
            Bones = Enumerable.Range(0, tracks).ToArray();
        if (Bones.Length != tracks)
            throw new InvalidDataException("Mismatched Havok binding and tracks");
        Encoding = animation.Type;
        if (animation is Havok.Interleaved raw)
        {
            var interleaved = new InterleavedAnimation(raw, tracks);
            Frames = interleaved.Frames;
            Sampler = interleaved;
        }
        else
            Sampler = new Spline((Havok.Compressed)animation);
    }

    public BonePose[] Sample(float seconds)
    {
        var poses = new BonePose[Bones.Length];
        lock (Sampler)
            Sampler.Sample(seconds, (j, t, r, s) => poses[j] = new(t, r, s));
        return poses;
    }
}

internal sealed class HavokFile
{
    #region Fields

    readonly List<Havok.Node> objects;
    readonly Havok.AnimationContainer container;

    #endregion

    public HavokFile(byte[] bytes, int start, int end)
    {
        var reader = new Havok(bytes, start, end);
        objects = reader.Read();
        container =
            reader.Container ?? throw new InvalidDataException("Missing Havok animation container");
    }

    T Resolve<T>(int id)
        where T : Havok.Node
    {
        if ((uint)id >= objects.Count)
            throw new InvalidDataException($"Invalid Havok reference {id} for {typeof(T).Name}");
        return objects[id] as T
            ?? throw new InvalidDataException(
                $"Expected {typeof(T).Name} at object {id}, found {objects[id].Type}"
            );
    }

    public SkeletonRig Rig()
    {
        var sk = Resolve<Havok.Skeleton>(container.Skeletons.FirstOrDefault());
        var bones = sk.Bones;
        var pose = sk.ReferencePose;
        var parents = sk.ParentIndices;
        if (
            parents.Length is 0 or > 4096
            || parents.Length != bones.Length
            || pose.Length != bones.Length
        )
            throw new InvalidDataException("Mismatched Havok skeleton arrays");
        var rest = new BonePose[bones.Length];
        var names = new string[bones.Length];
        for (int j = 0; j < bones.Length; j++)
        {
            names[j] = bones[j].Name;
            if (parents[j] < -1 || parents[j] >= j || pose[j] is not float[] a || a.Length != 12)
                throw new InvalidDataException($"Invalid bone {j}");
            rest[j] = new(
                new(a[0], a[1], a[2]),
                new(a[4], a[5], a[6], a[7]),
                new(a[8], a[9], a[10])
            );
        }
        return new(sk.Name, names, parents, rest);
    }

    public AnimationBinding Binding(int index)
    {
        var ids = container.Bindings;
        if ((uint)index >= ids.Length)
            throw new InvalidDataException($"Missing PAP binding {index}");
        var binding = Resolve<Havok.Binding>(ids[index]);
        return new(binding, Resolve<Havok.Animation>(binding.AnimationId));
    }

    public AnimationBinding[] Bindings() =>
        Enumerable.Range(0, container.Bindings.Length).Select(Binding).ToArray();
}
