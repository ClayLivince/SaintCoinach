#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Threading;
using G = SaintCoinach.Graphics;
using SC = SaintCoinach.IO;

namespace SaintCoinach.Graphics.Preview;

using SaintCoinach.Graphics.Effect;
using SaintCoinach.Graphics.Scene;
using Vector3 = System.Numerics.Vector3;
using Vector4 = System.Numerics.Vector4;

public readonly record struct MotionTiming(int Frames, float Start, float End)
{
    public static MotionTiming? Create(int frames, float start, float end) =>
        frames > 0 && start is >= 0 and <= 36000 && end is >= 0 and <= 36000 && end != start
            ? new(frames, start, end)
            : null;

    // TMB rate controls cue playback. Source PAP frame numbers stay in 30 Hz units.
    public float Sample(float seconds, float rate) =>
        float.Lerp(Start, End, Math.Clamp(seconds * rate / Frames, 0, 1)) / 30f;
}

public sealed partial class Motion
{
    #region Fields

    readonly Matrix4x4[] normalTransforms;
    readonly List<Action<Matrix4x4[]>> skins = [];
    readonly Matrix4x4[] rest,
        inverse,
        world,
        local,
        skin;
    readonly int[] parents;
    readonly float height;

    #endregion

    sealed record Clip(IAnimationSampler Sampler, int[] Map, bool Additive, Matrix4x4[]? Retarget);

    readonly Clip first;
    readonly Func<byte[], int, Clip> bindNext;
    readonly List<(int Frame, Clip Clip, bool Loop, MotionTiming? Timing)> clips = [];

    #region Properties

    public MotionTiming? FirstTiming { get; set; }
    public int ClipCount =>
        bodyCues.Count + gestureCues.Count > 0
            ? bodyCues.Count + gestureCues.Count
            : 1 + clips.Count;
    public float FrameRate { get; set; } = 30;
    public int CurrentClip { get; private set; }

    #endregion

    public void Append(
        byte[] bytes,
        int index,
        int frame,
        bool loop = false,
        MotionTiming? timing = null
    )
    {
        if (frame <= 0 || clips.Count > 0 && frame <= clips[^1].Frame)
            throw new ArgumentException("Motion frames must increase.");
        clips.Add((frame, bindNext(bytes, index), loop, timing));
    }

    Clip Bind(
        SC.PackCollection packs,
        byte[] pap,
        int index,
        string skeleton,
        string[] names,
        CharacterModel? character
    )
    {
        int n = parents.Length;
        var binding = PapFile.ReadContainer(pap).Binding(index);
        var spline = binding.Sampler;
        bool additive = binding.BlendHint != 0;
        var map = binding.Bones;
        if (!float.IsFinite(spline.Duration) || spline.Duration <= 0)
            throw new InvalidDataException("Invalid clip duration.");
        var sourcePath = PapFile.IsLegacy(pap) ? skeleton : Defaults(pap).Skeleton;
        Matrix4x4[]? retarget = null;
        if (character != null && sourcePath != skeleton && packs.FileExists(sourcePath))
        {
            var source = ReadRig(packs, sourcePath);
            var targets = source.Names.Select(name => Array.IndexOf(names, name)).ToArray();
            retarget = Enumerable.Repeat(Matrix4x4.Identity, n).ToArray();
            for (int i = 0; i < targets.Length; i++)
            {
                int target = targets[i];
                if (target < 0)
                    continue;
                if (Matrix4x4.Invert(source.BindPose[i], out var inv))
                    retarget[target] = inv * rest[target];
            }
            map = map.Select(i => (uint)i < targets.Length ? targets[i] : -1).ToArray();
        }
        if (map.Any(i => i >= n))
            throw new RigMismatch(binding.Skeleton);
        return new(spline, map, additive, retarget);
    }

    readonly Dictionary<string, int> boneIndices = new(StringComparer.OrdinalIgnoreCase);

    internal EffectPose CaptureScenePose(Matrix4x4 actor) =>
        new(boneIndices, world, height, 0) { Center = Scene.Center.Y, SceneRoot = actor };

    public EffectPose CaptureEffectPose(float targetDistance = 0, EffectPose? target = null) =>
        new(boneIndices, world, height, targetDistance, target) { Center = Scene.Center.Y };

    public Scene Scene { get; } = new();
    public float Duration
    {
        get
        {
            var timing = clips.Count == 0 ? FirstTiming : clips[^1].Timing;
            return (clips.Count == 0 ? 0 : clips[^1].Frame / FrameRate)
                + (
                    timing?.Frames / FrameRate
                    ?? (clips.Count == 0 ? first : clips[^1].Clip).Sampler.Duration * 30 / FrameRate
                );
        }
    }
    public string Summary =>
        (PreviewFace == null ? "" : $"Using clip rig {PreviewFace} · ")
        + $"{first.Map.Length} tracks · {parents.Length} bones · {Scene.Vertices:N0} vertices"
        + (first.Additive ? " · additive" : "");

    public static (string Skeleton, string Model) Defaults(byte[] pap) =>
        Defaults(PapFile.ReadHeader(pap));

    static (string Skeleton, string Model) Defaults(PapFile.HeaderData header)
    {
        if (header.IsLegacy && header.ModelType == 255)
            return ("", "");
        string id = header.ModelId.ToString("D4");
        var (dir, key) = header.ModelType switch
        {
            1 => ("monster", "m" + id),
            2 => ("demihuman", "d" + id),
            3 => ("weapon", "w" + id),
            _ => ("human", "c" + id),
        };
        string root = $"chara/{dir}/{key}";
        string mdl = dir switch
        {
            "monster" or "weapon" => $"{root}/obj/body/b0001/model/{key}b0001.mdl",
            "demihuman" => $"{root}/obj/equipment/e0001/model/{key}e0001_top.mdl",
            _ => string.Join(
                " + ",
                new[] { "top", "glv", "dwn", "sho" }
                    .Select(x => $"chara/equipment/e0000/model/{key}e0000_{x}.mdl")
                    .Append($"{root}/obj/face/f0001/model/{key}f0001_fac.mdl")
                    .Append($"{root}/obj/hair/h0001/model/{key}h0001_hir.mdl")
            ),
        };
        return ($"{root}/skeleton/base/b0001/skl_{key}b0001.sklb", mdl);
    }

    public static (string Skeleton, string Model) SelectRig(
        SC.PackCollection packs,
        byte[] pap,
        string path
    )
    {
        var header = PapFile.ReadHeader(pap);
        var parts = path.ToLowerInvariant().Split('/');
        if (
            header.IsLegacy
            && parts.Length >= 4
            && parts[0] == "chara"
            && parts[1] == "monster"
            && parts[2].Length == 5
            && parts[2][0] == 'm'
            && ushort.TryParse(parts[2].AsSpan(1), out var monster)
        )
        {
            header.ModelId = unchecked((ushort)monster);
            header.ModelType = 1;
            header.Variant = 0;
        }
        var (sk, mdl) = Defaults(header);
        if (
            parts.Length > 5
            && parts[1] == "human"
            && parts[3] == "animation"
            && parts[4].StartsWith('f')
        )
        {
            string c = parts[2],
                f = parts[4],
                root = $"chara/human/{c}";
            var faceSk = $"{root}/skeleton/face/{f}/skl_{c}{f}.sklb";
            var face = $"{root}/obj/face/{f}/model/{c}{f}_fac.mdl";
            if (packs.FileExists(faceSk) && packs.FileExists(face))
                return (faceSk, face);
        }
        var valid = mdl.Split(" + ").Where(packs.FileExists).ToList();
        if (valid.Count == 0 && header.ModelType is 1 or 3)
        {
            for (int i = 2; i <= 128; i++)
            {
                string candidate = mdl.Replace("b0001", $"b{i:D4}");
                if (packs.FileExists(candidate))
                {
                    valid.Add(candidate);
                    break;
                }
            }
        }
        if (header.ModelType == 0 && valid.Count < 4)
        {
            string shared = header.ModelId / 100 % 2 == 0 ? "c0201" : "c0101";
            foreach (
                string piece in mdl.Split(" + ")
                    .Where(x => x.Contains("/equipment/") && !valid.Contains(x))
            )
            {
                var other = piece.Replace(sk.Split('/')[2], shared);
                if (packs.FileExists(other))
                    valid.Add(other);
            }
        }
        return (sk, valid.Count == 0 ? mdl : string.Join(" + ", valid));
    }

    static Matrix4x4 Compose(Vector3 t, Quaternion r, Vector3 s) =>
        Matrix4x4.CreateScale(s)
        * Matrix4x4.CreateFromQuaternion(r)
        * Matrix4x4.CreateTranslation(t);

    sealed class RigMismatch(string? original) : Exception("Check the SKLB for this PAP.")
    {
        public string? Original => original;
    }

    public string? PreviewFace { get; private set; }

    public static Motion Preview(
        SC.PackCollection packs,
        byte[] pap,
        int index,
        string skeleton,
        string models,
        CancellationToken ct,
        bool automatic,
        CharacterModel? character = null
    )
    {
        try
        {
            return new Motion(packs, pap, index, skeleton, models, ct, character);
        }
        catch (RigMismatch e)
            when (automatic && skeleton.Contains("/skeleton/face/") && e.Original != null)
        {
            var match = System.Text.RegularExpressions.Regex.Match(
                e.Original,
                @"^(c[0-9]{4})(f[0-9]{4})_"
            );
            if (!match.Success)
                throw;
            string c = match.Groups[1].Value,
                f = match.Groups[2].Value,
                root = $"chara/human/{c}";
            string sk = $"{root}/skeleton/face/{f}/skl_{c}{f}.sklb",
                mdl = $"{root}/obj/face/{f}/model/{c}{f}_fac.mdl";
            if (sk == skeleton || !packs.FileExists(sk) || !packs.FileExists(mdl))
                throw;
            return new Motion(packs, pap, index, sk, mdl, ct) { PreviewFace = c + f };
        }
    }

    static (string[] Names, int[] Parents, Matrix4x4[] BindPose, Matrix4x4[] World) ReadRig(
        SC.PackCollection packs,
        string skeleton
    )
    {
        var file = packs.GetFile(skeleton);
        if (file.CommonHeader.Length > 8 << 20)
            throw new InvalidDataException("Skeleton too large");
        var b = file.GetData();
        var rig = SklbFile.Read(b).ReadRig();
        return (
            rig.Bones,
            rig.Parents,
            rig.ReferencePose.Select(p => p.Matrix).ToArray(),
            rig.WorldPose()
        );
    }

    internal static SceneRig LoadRig(
        SC.PackCollection packs,
        string skeleton,
        string? face,
        float height
    )
    {
        var rig = ReadRig(packs, skeleton);
        if (face != null)
            rig = WithFace(packs, rig, face, out _);
        return new(rig.Names, rig.Parents, rig.World, rig.World, height);
    }

    internal static Dictionary<string, Matrix4x4> BoneMap(string[] names, Matrix4x4[] transforms)
    {
        var result = new Dictionary<string, Matrix4x4>(StringComparer.Ordinal);
        for (int j = 0; j < names.Length; j++)
            result.TryAdd(names[j], transforms[j]);
        return result;
    }

    internal static Dictionary<string, Matrix4x4> BindTransforms(
        SC.PackCollection packs,
        string skeleton
    )
    {
        var rig = ReadRig(packs, skeleton);
        return BoneMap(rig.Names, rig.World);
    }

    public Motion(
        SC.PackCollection packs,
        byte[] pap,
        int index,
        string skeleton,
        string models,
        CancellationToken ct,
        CharacterModel? character = null,
        G.ImcVariant? variant = null
    )
        : this(packs, pap, index, skeleton, models, ct, character, variant, false) { }

    internal Motion(
        SC.PackCollection packs,
        byte[] pap,
        int index,
        string skeleton,
        string models,
        CancellationToken ct,
        CharacterModel? character,
        G.ImcVariant? variant,
        bool attachFace
    )
    {
        Scene.Skin = character?.Skin;
        var rig = ReadRig(packs, skeleton);
        if (attachFace && character?.FaceSkeleton is { } facePath)
            rig = WithFace(packs, rig, facePath, out faceMap);
        if (skeleton.StartsWith("chara/monster/"))
            mountKey = skeleton.Split('/')[2];
        var names = rig.Names;
        for (int i = 0; i < names.Length; i++)
            boneIndices.TryAdd(names[i], i);
        height = character?.Look?.Height ?? 1;
        if (character?.Look is { } appearance)
            Scene.Customize(appearance, BoneMap(names, rig.World));
        parents = rig.Parents;
        rest = rig.BindPose;
        world = rig.World;
        if (attachFace)
            ReadCameraAnchors(packs, skeleton);
        int n = parents.Length;
        inverse = new Matrix4x4[n];
        skin = new Matrix4x4[n];
        normalTransforms = new Matrix4x4[n];
        local = new Matrix4x4[n];
        for (int i = 0; i < n; i++)
            if (!Matrix4x4.Invert(world[i], out inverse[i]))
                throw new InvalidDataException("Invalid rest pose");
        first = Bind(packs, pap, index, skeleton, names, character);
        bindNext = (bytes, i) => Bind(packs, bytes, i, skeleton, names, character);
        var paths = models.Split(
            '+',
            StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries
        );
        if (paths.Length is 0 or > 24)
            throw new InvalidDataException("Choose 1–24 model paths.");
        int weighted = 0,
            total = 0;
        var sceneRig = new SceneRig(names, parents, world, world, height);
        Scene.CaptureMesh = (mesh, part) =>
        {
            var binding = MeshSkin.Bind(sceneRig, mesh, part, true);
            if (binding == null)
                return;
            part.SkinBinding = binding;
            var positions = binding.Positions;
            var normals = binding.Normals;
            int width = binding.Width;
            var links = binding.Links;
            total += positions.Length;
            weighted += binding.WeightedVertices;
            var bindFrames = part.ShaderAttributes is { } attributes
                ? Enumerable
                    .Range(0, positions.Length)
                    .Select(index => TangentFrame.Read(attributes, index))
                    .ToArray()
                : null;
            skins.Add(matrices =>
            {
                for (int i = 0; i < positions.Length; i++)
                {
                    TangentFrame frame = default;
                    Vector3 p = default,
                        normal = default;
                    float sum = 0;
                    for (int j = 0; j < width; j++)
                    {
                        var (bone, w) = links[i * width + j];
                        if (w == 0)
                            continue;
                        p += Vector3.Transform(positions[i], matrices[bone]) * w;
                        normal += Vector3.TransformNormal(normals[i], normalTransforms[bone]) * w;
                        if (bindFrames != null)
                            frame = frame.WeightedAdd(bindFrames[i].Transform(matrices[bone]), w);
                        sum += w;
                    }
                    if (sum == 0)
                        continue;
                    part.Positions[i] = p / sum;
                    if (part.ShaderAttributes is { } stream)
                        frame.Orthogonalized(normal).Write(stream, i);
                    part.Normals[i] =
                        normal.LengthSquared() > 1e-10f ? Vector3.Normalize(normal) : Vector3.UnitY;
                }
            });
        };
        // The same MDL can occur in both hands or in several disjoint PAP prop windows.
        var components = character
            ?.Parts.GroupBy(part => part.Path, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(
                group => group.Key,
                group => new Queue<CharacterPart>(group),
                StringComparer.OrdinalIgnoreCase
            );
        foreach (string path in paths)
        {
            ct.ThrowIfCancellationRequested();
            if (packs.GetFile(path) is not G.ModelFile mdl)
                throw new InvalidDataException("Expected MDL");
            var component =
                components?.TryGetValue(path, out var matches) == true
                && matches.TryDequeue(out var matched)
                    ? matched
                    : null;
            Scene.FitBody(packs, component?.SourceBody ?? 0, character?.Body ?? 0, component?.Slot);
            if (component?.Attachment is { } joint)
            {
                int bone = Array.IndexOf(names, joint);
                if (bone < 0)
                    continue;
                var weaponFrame = BindWeapon(packs, component, bone, ct);
                int meshIndex = 0;
                var capture = Scene.CaptureMesh;
                Scene.CaptureMesh = (_, part) =>
                {
                    int mesh = meshIndex++;
                    var bindPositions = part.Positions.ToArray();
                    var bindNormals = part.Normals.ToArray();
                    var bindAttributes = part.ShaderAttributes?.ToArray();
                    var bindings = new Dictionary<int, MeshSkin>();
                    skins.Add(_ =>
                    {
                        if (
                            component.PropFrames is { } span
                            && (attachmentTime * 30 < span.Start || attachmentTime * 30 >= span.End)
                        )
                        {
                            Array.Clear(part.Positions);
                            part.SkinBinding = null;
                            return;
                        }
                        var (weapon, activeBone, activeOffset) = weaponFrame();
                        var restAttachment = activeOffset * sceneRig.BindWorld[activeBone];
                        if (!bindings.TryGetValue(activeBone, out var rigidBinding))
                        {
                            rigidBinding = MeshSkin.Attach(sceneRig, part, names[activeBone])! with
                            {
                                Positions = new Vector3[bindPositions.Length],
                                Normals = new Vector3[bindNormals.Length],
                            };
                            bindings.Add(activeBone, rigidBinding);
                        }
                        var source =
                            weapon != null && mesh < weapon.Scene.Parts.Count
                                ? weapon.Scene.Parts[mesh]
                                : null;
                        if (source?.Positions.Length != part.Positions.Length)
                            source = null;
                        var positions = source?.Positions ?? bindPositions;
                        var normals = source?.Normals ?? bindNormals;
                        float scale = source == null ? height : 1;
                        var attachment = activeOffset * world[activeBone];
                        var normalAttachment = Matrix4x4.Invert(
                            attachment,
                            out var inverseAttachment
                        )
                            ? Matrix4x4.Transpose(inverseAttachment)
                            : attachment;
                        part.SkinBinding = rigidBinding;
                        for (int i = 0; i < positions.Length; i++)
                        {
                            part.Positions[i] =
                                Vector3.Transform(positions[i] / scale, attachment) * height;
                            part.Normals[i] = Vector3.Normalize(
                                Vector3.TransformNormal(normals[i], normalAttachment)
                            );
                            rigidBinding.Positions[i] =
                                Vector3.Transform(positions[i] / scale, restAttachment) * height;
                            rigidBinding.Normals[i] = Vector3.TransformNormal(
                                normals[i],
                                restAttachment
                            );
                            if (
                                part.ShaderAttributes is { } stream
                                && (source?.ShaderAttributes ?? bindAttributes) is { } input
                            )
                                TangentFrame
                                    .Read(input, i)
                                    .Transform(attachment)
                                    .Orthogonalized(part.Normals[i])
                                    .Write(stream, i);
                        }
                    });
                };
                Scene.Add(
                    mdl.GetModelDefinition(),
                    Matrix4x4.Identity,
                    ct,
                    variant: component.Material
                );
                Scene.CaptureMesh = capture;
            }
            else
                Scene.Add(
                    mdl.GetModelDefinition(),
                    Matrix4x4.Identity,
                    ct,
                    variant: component?.Material ?? variant
                );
            if (Scene.Triangles > 300000)
                throw new InvalidDataException("Animation preview limit is 300k triangles");
        }
        Scene.CaptureMesh = null;
        if (weighted == 0 || weighted < total / 2)
            throw new InvalidDataException(
                "Too few matching skin weights. Select a model using this skeleton."
            );
        Sample(0);
    }

    public static Motion? TargetIdle(
        SC.PackCollection packs,
        string skeleton,
        string models,
        CancellationToken ct,
        CharacterModel? character,
        G.ImcVariant? variant,
        IEnumerable<G.PapFile.MonsterAnimation> indexed
    )
    {
        // Prefer the target's resident bank. Benchmarks may contain only the
        // shared human bank, or an unnamed monster PAP in the archive index.
        IEnumerable<SC.FileDefault> Banks()
        {
            const string suffix = "/animation/a0001/bt_common/resident/idle.pap";
            string root = skeleton.Split("/skeleton/")[0];
            if (packs.TryGetFile(root + suffix, out var own) && own is SC.FileDefault file)
                yield return file;
            if (
                character != null
                && root != "chara/human/c0101"
                && packs.TryGetFile("chara/human/c0101" + suffix, out var shared)
                && shared is SC.FileDefault human
            )
                yield return human;
            foreach (
                var bank in indexed
                    .Where(animation =>
                        animation.Clip.Name
                            is "cbba_add_dmg_f"
                                or "cbna_add_dmg_f"
                                or "cbbm_id0"
                                or "cbnm_id0"
                    )
                    .OrderByDescending(animation => animation.Clip.Name.EndsWith("dmg_f"))
                    .DistinctBy(animation => animation.Entry.FileKey)
            )
                yield return bank.File;
        }
        Motion? idle = null;
        (byte[] Bytes, int Index)? overlay = null;
        foreach (var bank in Banks())
        {
            ct.ThrowIfCancellationRequested();
            try
            {
                if (bank.UncompressedLength > 48 << 20)
                    continue;
                var clips = G.PapFile.ReadClipIndex(bank).Where(clip => clip.Index >= 0).ToArray();
                var rest = clips.FirstOrDefault(clip => clip.Name is "cbbm_id0" or "cbnm_id0");
                var hit = clips.FirstOrDefault(clip =>
                    clip.Name is "cbba_add_dmg_f" or "cbna_add_dmg_f"
                );
                if (hit.Name != null)
                    overlay = (bank.GetData(), hit.Index);
                if (idle == null && rest.Name != null)
                {
                    var data = hit.Name != null ? overlay!.Value.Bytes : bank.GetData();
                    var candidate = new Motion(
                        packs,
                        data,
                        rest.Index,
                        skeleton,
                        models,
                        ct,
                        character,
                        variant
                    );
                    if (candidate.Duration > 0)
                    {
                        candidate.Sample(0);
                        idle = candidate;
                    }
                }
                if (idle != null && overlay is { } damage)
                {
                    idle.reaction = idle.bindNext(damage.Bytes, damage.Index);
                    try
                    {
                        idle.Sample(0, idle.ReactionDuration * .25f);
                    }
                    catch
                    {
                        idle.reaction = null;
                        throw;
                    }
                    finally
                    {
                        idle.Sample(0);
                    }
                    break;
                }
            }
            catch (Exception e) when (e is not (OperationCanceledException or OutOfMemoryException))
            {
                System.Diagnostics.Debug.WriteLine(e.Message);
            }
        }
        return idle;
    }

    Clip? reaction;
    public float ReactionDuration => reaction?.Sampler.Duration ?? 0;

    private void SampleBody(Clip clip, float seconds, Matrix4x4[] destination)
    {
        clip.Sampler.Sample(
            Math.Clamp(seconds, 0, clip.Sampler.Duration),
            (track, translation, rotation, scale) =>
            {
                int bone = clip.Map[track];
                if (bone < 0)
                    return;
                var pose = Compose(translation, rotation, scale);
                destination[bone] =
                    clip.Additive ? pose * rest[bone]
                    : clip.Retarget != null ? pose * clip.Retarget[bone]
                    : pose;
            }
        );
    }

    public void Sample(float seconds) => Sample(seconds, -1);

    public void Sample(float seconds, float hitAge) => Sample(seconds, hitAge, false);

    void Sample(float seconds, float hitAge, bool restPose)
    {
        float timelineSeconds = seconds;
        rest.CopyTo(local, 0);
        if (bodyCues.Count != 0 || gestureCues.Count != 0)
        {
            (CurrentClip, attachmentTime) = SampleCutsceneBody(faceTime, local);
            weaponTime = attachmentTime;
        }
        else
        {
            CurrentClip = clips.FindLastIndex(c => c.Frame / FrameRate <= seconds) + 1;
            var bodyClip = CurrentClip == 0 ? first : clips[CurrentClip - 1].Clip;
            if (CurrentClip > 0)
                seconds -= clips[CurrentClip - 1].Frame / FrameRate;
            float elapsed = seconds * FrameRate / 30;
            var timing = CurrentClip == 0 ? FirstTiming : clips[CurrentClip - 1].Timing;
            seconds = timing?.Sample(seconds, FrameRate) ?? seconds * FrameRate / 30;
            if (
                timing == null
                && CurrentClip > 0
                && CurrentClip < clips.Count
                && clips[CurrentClip - 1].Loop
            )
                seconds %= bodyClip.Sampler.Duration;
            if (restPose && intro is { } idle && idle.Sampler.Duration > 0)
            {
                bodyClip = idle;
                seconds = (timelineSeconds + CutsceneStart / FrameRate) % bodyClip.Sampler.Duration;
                restPose = false;
            }
            attachmentTime = seconds;
            weaponTime = elapsed;
            if (!restPose)
                SampleBody(bodyClip, seconds, local);
        }
        // Damage PAPs are local deltas over a running idle. Sample from the
        // same timeline on seeks and loops, before propagating parent bones.
        if (reaction is { } hit && hitAge >= 0 && hitAge < hit.Sampler.Duration)
        {
            hit.Sampler.Sample(
                hitAge,
                (i, t, q, s) =>
                {
                    int bone = hit.Map[i];
                    if (bone < 0)
                        return;
                    var delta = Compose(t, q, s);
                    local[bone] =
                        hit.Additive ? delta * local[bone]
                        : hit.Retarget != null ? delta * hit.Retarget[bone]
                        : delta;
                }
            );
        }
        SampleExpression();
        for (int i = 0; i < parents.Length; i++)
        {
            world[i] = parents[i] < 0 ? local[i] : local[i] * world[parents[i]];
            skin[i] = inverse[i] * world[i];
            skin[i].Translation *= height;
            normalTransforms[i] = Matrix4x4.Invert(skin[i], out var inverseSkin)
                ? Matrix4x4.Transpose(inverseSkin)
                : skin[i];
        }
        if (weaponSteps.Count != 0)
            WeaponClip = null;
        WeaponEffects.Clear();
        foreach (var deform in skins)
            deform(skin);
        sampleRider?.Invoke(timelineSeconds * FrameRate / 30);
    }

    public int AppendSequence(
        SC.PackCollection packs,
        byte[] data,
        IEnumerable<TimelineClip> sequence,
        CancellationToken token,
        Action<string>? log = null
    )
    {
        int skipped = 0;
        var steps = sequence.Where(clip => clip.IsMotion).ToArray();
        foreach (var step in steps.Skip(1))
        {
            token.ThrowIfCancellationRequested();
            try
            {
                var file = packs.GetFile(step.Path);
                if (file.CommonHeader.Length > 48 << 20)
                    throw new IOException("PAP too large");
                var bytes = step.Path == steps[0].Path ? data : file.GetData();
                var track = PapFile
                    .ReadClips(bytes)
                    .First(clip =>
                        clip.Index >= 0
                        && (
                            step.Clip == null
                            || string.Equals(
                                clip.Name,
                                step.Clip,
                                StringComparison.OrdinalIgnoreCase
                            )
                        )
                    );
                Append(
                    bytes,
                    track.Index,
                    step.Frame - steps[0].Frame,
                    track.Name.EndsWith("lp"),
                    step.Timing
                );
                foreach (var add in weaponSteps)
                    add(step, clips.Count, token);
            }
            catch (Exception ex)
                when (ex is not (OperationCanceledException or OutOfMemoryException))
            {
                skipped++;
                log?.Invoke(step + " " + ex.Message);
            }
        }
        return skipped;
    }
}
