#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using SaintCoinach.Inspection;

namespace SaintCoinach.Graphics.Cutscene;

using SaintCoinach.Graphics.Preview;

public sealed record CutsceneClip(string Path, PapFile.Clip Clip);

public sealed class CutsceneAnimations
{
    #region Fields

    readonly IO.PackCollection packs;
    readonly ILookup<uint, CutsceneMotion> motions;
    private readonly Dictionary<string, CutsceneClip[]> supplementalClips = new(
        StringComparer.OrdinalIgnoreCase
    );

    #endregion
    #region Properties

    public ILookup<string, CutsceneClip> Clips { get; }

    #endregion

    public CutsceneAnimations(
        IO.PackCollection packs,
        CutsceneSequence sequence,
        CancellationToken token,
        Action<string> log
    )
    {
        this.packs = packs;
        motions = sequence
            .Tracks.ResolveMotions(packs, token, log)
            .ToLookup(motion => motion.Participant);
        List<CutsceneClip> clips = [];
        foreach (
            string path in sequence
                .Resources.Select(x => x.Path)
                .Distinct()
                .Where(x => x.EndsWith(".pap", StringComparison.OrdinalIgnoreCase))
        )
        {
            token.ThrowIfCancellationRequested();
            try
            {
                if (!packs.TryGetFile(path, out var entry) || entry is not IO.FileDefault file)
                {
                    log("Missing " + path);
                    continue;
                }
                foreach (var clip in PapFile.ReadClipIndex(file))
                    clips.Add(new(path, clip));
            }
            catch (Exception e) when (e is not (OutOfMemoryException or OperationCanceledException))
            {
                log(path + "   " + e.Message);
            }
        }
        Clips = clips.ToLookup(c => c.Clip.Name, StringComparer.OrdinalIgnoreCase);
    }

    private CutsceneClip? FindClip(string path, CutsceneMotion cue, Action<string> log)
    {
        if (!supplementalClips.TryGetValue(path, out var entries))
        {
            entries = [];
            try
            {
                if (packs.TryGetFile(path, out var source) && source is IO.FileDefault file)
                    entries = PapFile
                        .ReadClipIndex(file)
                        .Select(clip => new CutsceneClip(path, clip))
                        .ToArray();
            }
            catch (Exception error)
                when (error
                        is System.IO.InvalidDataException
                            or System.IO.IOException
                            or OverflowException
                )
            {
                log($"{path}   {error.Message}");
            }
            supplementalClips[path] = entries;
        }
        return entries.FirstOrDefault(entry =>
            entry.Clip.IsFace == cue.Face
            && string.Equals(entry.Clip.Name, cue.Name, StringComparison.OrdinalIgnoreCase)
        );
    }

    private IEnumerable<string> AnimationRoots(string root)
    {
        yield return root;
        if (
            !root.StartsWith("chara/human/c", StringComparison.Ordinal)
            || !int.TryParse(root.AsSpan(13, 4), out var code)
        )
            yield break;
        var parents = BoneDeformer.For(packs);
        var seen = new HashSet<int> { code };
        while (parents.Parent(code) is int parent && seen.Add(parent))
        {
            yield return $"chara/human/c{parent:D4}/animation/";
            code = parent;
        }
        if (seen.Add(101))
            yield return "chara/human/c0101/animation/";
    }

    // The cut's own PAPs use cut/.../animation/human/cNNNN/pap/, while
    // shared motions use chara/human/cNNNN/animation/. Match the same rig in both.
    private CutsceneClip? BodyClip(string[] roots, CutsceneMotion cue, Action<string> log)
    {
        var candidates = Clips[cue.Name]
            .Where(clip => !clip.Clip.IsFace && clip.Clip.Index >= 0)
            .ToArray();
        foreach (var root in roots)
        {
            string actor = root["chara/".Length..^"/animation/".Length];
            var match =
                candidates.FirstOrDefault(clip =>
                    clip.Path.Contains(
                        "/animation/" + actor + "/pap/",
                        StringComparison.OrdinalIgnoreCase
                    )
                )
                ?? candidates.FirstOrDefault(clip =>
                    clip.Path.StartsWith(root, StringComparison.OrdinalIgnoreCase)
                );
            if (match != null)
                return match;
        }
        // Only retarget between human skeletons. Props and monsters use disjoint rigs.
        if (roots[0].StartsWith("chara/human/", StringComparison.Ordinal))
        {
            var human = candidates.FirstOrDefault(clip =>
                clip.Path.Contains("/animation/human/", StringComparison.OrdinalIgnoreCase)
                || clip.Path.StartsWith("chara/human/", StringComparison.OrdinalIgnoreCase)
            );
            if (human != null)
                return human;
        }
        foreach (var root in roots)
        foreach (string file in ResidentBanks)
        {
            var clip = FindClip(root + "a0001/bt_common/resident/" + file + ".pap", cue, log);
            if (clip != null)
                return clip;
        }
        return null;
    }

    static readonly string[] ResidentBanks =
    [
        "idle",
        "event",
        "move_a",
        "move_b",
        "original",
        "action",
        "action0",
        "action_rtg1",
        "monster",
        "extra",
        "mount",
        "ornament",
        "swim_original",
        "swo_idle",
        "swo_move_a",
        "swo_move_b",
        "swu_idle",
        "swu_move_a",
        "swu_move_b",
    ];

    public Motion? Bind(CutsceneInstance actor, CancellationToken token, Action<string> log)
    {
        if (actor.Model == null)
            return null;
        string models = actor.Character?.Paths ?? string.Join(" + ", actor.Model.ModelPaths);
        string? rig = actor.Character?.Skeleton ?? actor.Model.ModelPaths.FirstOrDefault();
        if (rig == null || !rig.StartsWith("chara/", StringComparison.Ordinal))
            return null;
        string root = string.Join('/', rig.Split('/').Take(3)) + "/animation/";
        Motion? motion = null;
        var roots = AnimationRoots(root).ToArray();
        var loaded = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
        var faces = new List<(CutsceneMotion Cue, CutsceneClip? Clip)>();
        foreach (var cue in motions[actor.Participant.Id])
        {
            token.ThrowIfCancellationRequested();
            var candidates = Clips[cue.Name].Where(c => c.Clip.IsFace == cue.Face);
            if (cue.Face)
            {
                var target = actor.Character?.FaceSkeleton?.Replace(
                    "/skeleton/face/",
                    "/animation/"
                );
                string? folder = target?[..(target.LastIndexOf('/') + 1)];
                CutsceneClip? faceClip = null;
                if (folder != null)
                {
                    var parts = folder.TrimEnd('/').Split('/');
                    string dedicated = $"/animation/human/{parts[2]}/{parts[^1]}/";
                    faceClip =
                        candidates.FirstOrDefault(clip =>
                            clip.Path.Contains(dedicated, StringComparison.OrdinalIgnoreCase)
                        )
                        ?? candidates.FirstOrDefault(clip =>
                            clip.Path.StartsWith(folder, StringComparison.OrdinalIgnoreCase)
                        );
                }
                if (faceClip == null && folder != null)
                {
                    // A player's selected face can differ from the one listed in CTRL.
                    // Reuse its relative animation path only if the new PAP names the same clip.
                    foreach (var candidate in candidates)
                    {
                        int rigStart = candidate.Path.IndexOf(
                            "/animation/f",
                            StringComparison.OrdinalIgnoreCase
                        );
                        if (rigStart < 0)
                            continue;
                        int suffix = candidate.Path.IndexOf('/', rigStart + "/animation/f".Length);
                        if (suffix < 0)
                            continue;
                        faceClip = FindClip(folder + candidate.Path[(suffix + 1)..], cue, log);
                        if (faceClip != null)
                            break;
                    }
                    faceClip ??= FindClip(folder + "resident/face.pap", cue, log);
                }
                faces.Add((cue, faceClip));
                continue;
            }
            var match = BodyClip(roots, cue, log);
            if (match == null)
            {
                log($"#{cue.Participant}   missing {cue.Name}");
                continue;
            }
            try
            {
                if (!loaded.TryGetValue(match.Path, out var data))
                    loaded[match.Path] = data = packs.GetFile(match.Path).GetData();
                bool initial = motion == null;
                if (motion == null)
                {
                    string skeleton = actor.Character?.Skeleton ?? Motion.Defaults(data).Skeleton;
                    motion = new Motion(
                        packs,
                        data,
                        match.Clip.Index,
                        skeleton,
                        models,
                        token,
                        actor.Character,
                        null,
                        true
                    );
                }
                motion.BindBodyCue(cue, match, data, initial);
            }
            catch (Exception e) when (e is not (OutOfMemoryException or OperationCanceledException))
            {
                log(cue.Name + "   " + e.Message);
            }
        }
        if (motion == null || motion.NeedsIntro)
        {
            // Before the first body cue keep the actor in its own resident pose.
            foreach (string bank in roots)
            {
                token.ThrowIfCancellationRequested();
                try
                {
                    if (
                        !packs.TryGetFile(bank + "a0001/bt_common/resident/idle.pap", out var file)
                        || file.CommonHeader.Length > 48 << 20
                    )
                        continue;
                    var data = file.GetData();
                    var idle = PapFile
                        .ReadClips(data)
                        .FirstOrDefault(x =>
                            x.Index >= 0 && x.Name.EndsWith("_id0", StringComparison.Ordinal)
                        );
                    if (idle.Name == null)
                        continue;
                    if (motion == null)
                    {
                        var skeleton = actor.Character?.Skeleton ?? Motion.Defaults(data).Skeleton;
                        motion = new Motion(
                            packs,
                            data,
                            idle.Index,
                            skeleton,
                            models,
                            token,
                            actor.Character,
                            null,
                            true
                        );
                        motion.LoopCutsceneIdle = true;
                    }
                    else
                        motion.BindIntro(data, idle.Index);
                    break;
                }
                catch (Exception e)
                    when (e is not (OutOfMemoryException or OperationCanceledException))
                {
                    log($"#{actor.Participant.Id}   idle   {e.Message}");
                }
            }
        }
        if (motion != null)
        {
            foreach (var (cue, clip) in faces)
            {
                token.ThrowIfCancellationRequested();
                try
                {
                    if (clip == null && cue.Name != "cfxf_base")
                        log($"#{cue.Participant}   no matching face rig for {cue.Name}");
                    motion.AddExpression(packs, cue, clip);
                }
                catch (Exception e)
                    when (e is not (OutOfMemoryException or OperationCanceledException))
                {
                    motion.AddExpression(packs, cue, null);
                    log(cue.Name + "   " + e.Message);
                }
            }
        }
        return motion;
    }
}
