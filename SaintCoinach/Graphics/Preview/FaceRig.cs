#nullable enable
using System;
using System.Collections.Generic;
using System.Numerics;

namespace SaintCoinach.Graphics.Preview;

using Vector3 = System.Numerics.Vector3;

internal sealed record FaceRig(string Skeleton, Dictionary<string, Matrix4x4> Bones)
{
    // The EST-selected skeleton supplies model-space pivots. Menu indices
    // are discrete styles, not distances. The amplitudes below are estimates.
    public Matrix4x4 Transform(string name, CharacterLook look)
    {
        var identity = Matrix4x4.Identity;
        if (
            !Bones.TryGetValue(name, out var joint)
            || !Bones.TryGetValue("j_f_eye_l", out var left)
            || !Bones.TryGetValue("j_f_eye_r", out var right)
        )
            return identity;
        var center = (left.Translation + right.Translation) * .5f;
        float span = Vector3.Distance(left.Translation, right.Translation);
        if (!(span is > .01f and < .3f))
            return identity;
        int Option(string key) => look.Get(key) & 127;
        int side =
            name.EndsWith("_l") ? 1
            : name.EndsWith("_r") ? -1
            : 0;
        var eye = side == 1 ? left.Translation : right.Translation;
        if (name.Contains("mab") && side != 0)
        {
            var (opening, tilt) = Option("EyeShape") switch
            {
                1 => (.043f, -.03f),
                2 => (-.018f, .015f),
                3 => (-.032f, .065f),
                4 => (.05f, .032f),
                5 => (.084f, -.02f),
                _ => (0f, 0f),
            };
            float pitch = name.Contains("up") ? -opening : opening * .48f;
            if (name.Contains("out") || name.Contains("in"))
                pitch *= .42f;
            return Matrix4x4.CreateRotationX(pitch, eye)
                * Matrix4x4.CreateRotationZ(side * tilt, eye);
        }
        if (name.Contains("mayu") || name.Contains("miken"))
        {
            var (lift, angle) = Option("Eyebrows") switch
            {
                1 => (-.018f, .065f),
                2 => (0f, -.035f),
                3 => (.024f, .09f),
                4 => (.035f, -.065f),
                _ => (0f, 0f),
            };
            var pivot = eye with { Y = joint.Translation.Y };
            return Matrix4x4.CreateRotationZ(side * angle, pivot)
                * Matrix4x4.CreateTranslation(0, lift * span, 0);
        }
        if (name.Contains("hana") && Bones.TryGetValue("j_f_uhana", out var bridge))
        {
            var (width, depth, pitch) = Option("Nose") switch
            {
                1 => (.92f, .97f, .02f),
                2 => (1.06f, .98f, -.03f),
                3 => (.97f, 1.045f, .025f),
                4 => (1.13f, 1.065f, -.04f),
                5 => (.88f, 1.04f, .05f),
                _ => (1f, 1f, 0f),
            };
            var pivot = new Vector3(center.X, bridge.Translation.Y, center.Z);
            return Matrix4x4.CreateScale(new Vector3(width, 1, depth), pivot)
                * Matrix4x4.CreateRotationX(pitch, pivot);
        }
        if (name.Contains("lip") && Bones.TryGetValue("j_f_ulip_01_l", out var lip))
        {
            var pivot = lip.Translation with { X = center.X };
            var (width, fullness) = Option("Mouth") switch
            {
                1 => (.94f, 1.03f),
                2 => (1.06f, .94f),
                3 => (1.035f, 1.08f),
                4 => (.96f, .9f),
                _ => (1f, 1f),
            };
            return Matrix4x4.CreateScale(new Vector3(width, fullness, fullness), pivot);
        }
        if (
            (name.Contains("dago") || name.Contains("dhoho"))
            && Bones.TryGetValue("j_f_dago", out var jaw)
        )
        {
            var (width, length) = Option("Jaw") switch
            {
                1 => (.94f, 1.04f),
                2 => (1.06f, .95f),
                3 => (1.07f, 1.055f),
                _ => (1f, 1f),
            };
            return Matrix4x4.CreateScale(new Vector3(width, length, 1), jaw.Translation);
        }
        return identity;
    }

    public static FaceRig? Read(IO.PackCollection packs, string? path)
    {
        if (path == null)
            return null;
        // EST stores (part, body) pairs followed by the parallel skeleton ID array.
        var parts = path.Split('/');
        if (
            parts.Length < 7
            || !ushort.TryParse(parts[2].AsSpan(1), out var body)
            || !ushort.TryParse(parts[5].AsSpan(1), out var face)
        )
            return null;
        return ReadPart(packs, body, face, "faceskeletontemplate", "face", 'f', face);
    }

    internal static FaceRig? ReadPart(
        IO.PackCollection packs,
        int body,
        int set,
        string table,
        string folder,
        char prefix,
        int fallback
    )
    {
        try
        {
            int id = fallback;
            if (packs.TryGetFile($"chara/xls/charadb/{table}.est", out var file))
            {
                var entries = new Inspection.EstFile(file.GetData());
                if (
                    (uint)body <= ushort.MaxValue
                    && (uint)set <= ushort.MaxValue
                    && entries.Find((ushort)body, (ushort)set) is { } skeleton
                )
                    id = skeleton;
            }
            if (id <= 0)
                return null;
            string key = $"c{body:D4}",
                f = $"{prefix}{id:D4}";
            string sk = $"chara/human/{key}/skeleton/{folder}/{f}/skl_{key}{f}.sklb";
            return packs.FileExists(sk) ? new(sk, Motion.BindTransforms(packs, sk)) : null;
        }
        catch (Exception e) when (e is not (OutOfMemoryException or OperationCanceledException))
        {
            return null;
        }
    }
}
