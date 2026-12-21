#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using SaintCoinach.Ex;
using SaintCoinach.Inspection;
using SC = SaintCoinach.IO;

namespace SaintCoinach.Graphics.Preview;

using SaintCoinach.Graphics.Effect;

public sealed record TimelineSource(string Kind, string Value, bool Suggested = false);

public sealed record TimelineClip(
    string Path,
    string? Clip = null,
    string Label = "",
    string Timeline = "",
    int Frame = 0,
    EffectPlacement? Placement = null,
    int Frames = 0
)
{
    #region Properties

    public string? WeaponKey { get; init; }
    public TimelineClip[]? Sequence { get; init; }
    public VisibilityCue[] Visibility { get; init; } = [];
    public int CastFrames { get; init; }
    public MotionTiming? Timing { get; init; }
    public bool Self { get; init; }
    public bool Friendly { get; init; }
    public bool Inferred { get; init; }
    public string Stage { get; init; } = "";
    public bool IsMotion => Path.EndsWith(".pap", StringComparison.OrdinalIgnoreCase);
    public bool IsEffect => Path.EndsWith(".avfx", StringComparison.OrdinalIgnoreCase);

    #endregion

    public TimelineClip[] Overlays(TimelineClip[] items)
    {
        if (Sequence != null)
            return Sequence
                .Where(clip => clip.IsEffect)
                .DistinctBy(clip => (clip.Path, clip.Frame, clip.Placement, clip.Frames))
                .ToArray();
        if (!IsMotion)
            return [];
        var effects =
            Stage == "Action" ? AlignedEffects(items) : items.Where(item => item.IsEffect);
        bool useCast =
            Stage == "Cast"
            || Stage == "Action" && !items.Any(clip => clip.Stage == "Cast" && clip.IsMotion);
        return effects
            .Where(clip =>
                (Stage == "Action" && clip.Stage == "Hit")
                || (
                    Timeline != "" && clip.Timeline == Timeline
                    || useCast && clip.Timeline == "" && clip.Stage == "Cast"
                )
            )
            .DistinctBy(clip => (clip.Path, clip.Frame, clip.Placement, clip.Frames))
            .ToArray();
    }

    // A shared AVFX can appear on both the caster's and target's timelines.
    // Use that event as a synchronization point for the other target layers.
    internal static IEnumerable<TimelineClip> AlignedEffects(TimelineClip[] items)
    {
        var scheduled = items
            .Where(cue => cue.IsEffect && cue.Stage == "Action")
            .ToLookup(cue => cue.Path, StringComparer.OrdinalIgnoreCase);
        var offsets = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        foreach (var cue in items.Where(cue => cue.IsEffect && cue.Stage == "Hit"))
        {
            var matches = scheduled[cue.Path];
            if (matches.Count() == 1)
                offsets.TryAdd(cue.Timeline, matches.First().Frame - cue.Frame);
        }
        foreach (var cue in items.Where(cue => cue.IsEffect))
        {
            if (cue.Stage != "Hit")
                yield return cue;
            else
            {
                bool anchored = offsets.TryGetValue(cue.Timeline, out int offset);
                int frame = cue.Frame + offset;
                if (scheduled[cue.Path].Any(match => !anchored || match.Frame == frame))
                    continue;
                yield return cue with
                {
                    Frame = frame,
                };
            }
        }
    }

    public override string ToString() =>
        Sequence != null
            ? $"Full timeline   ·   {Sequence.Count(clip => clip.Path.EndsWith(".pap"))} motions"
                + (Sequence.Any(clip => clip.Inferred) ? " (inferred)" : "")
            : string.Join("   ", new[] { Label, Clip, Path }.Where(x => !string.IsNullOrEmpty(x)));
}

public sealed class ActionTimelineResolver(
    ExCollection gameData,
    Func<string, CancellationToken, IEnumerable<string>>? paths = null,
    Action<string>? log = null
)
{
    #region Properties

    SC.PackCollection Packs => gameData.Packs;

    #endregion
    #region Fields

    readonly Dictionary<string, string[]> files = [];
    readonly Dictionary<string, ILookup<string, TimelineClip>> actors = [];

    #endregion

    T? Optional<T>(int id)
        where T : TypedRecord, ISheetRow<T> =>
        id > 0 ? gameData.TryGetSheet<T>()?.GetOrDefault(id) : null;

    static string Text(LocalizedText? value) => value?.ToString().Trim() ?? "";

    string ActionName(Xiv.Action row)
    {
        var name = Text(row.Name);
        if (name.Length != 0)
            return name;
        if (row.AnimationEndId != 0)
        {
            var key = Text(Optional<Xiv.ActionTimeline>(row.AnimationEndId)?.Key);
            return key.Length != 0 ? key : "Unnamed action";
        }
        return
            row.AnimationStartId > 0
            || row.ActionTimelineHitId > 0
            || row.VFXId > 0
            || row.OmenId > 0
            || row.OmenAltId > 0
            ? "Unnamed action"
            : "";
    }

    string[] Paths(string pack, CancellationToken ct)
    {
        if (files.TryGetValue(pack, out var result))
            return result;
        return files[pack] = (paths?.Invoke(pack, ct) ?? [])
            .Where(p => p.EndsWith(".pap") || p.EndsWith(".avfx"))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }

    public IEnumerable<(int Id, TimelineSource Source)> Browse(string name, CancellationToken ct)
    {
        if (name is ".pap" or ".avfx")
        {
            string ext = name;
            foreach (
                var pack in ext == ".pap"
                    ? new[] { "040000" }
                    : new[] { "080000", "040000", "010000" }
            )
            foreach (string path in Paths(pack, ct))
            {
                ct.ThrowIfCancellationRequested();
                if (path.EndsWith(ext))
                    yield return (0, new TimelineSource("file", path));
            }
            yield break;
        }
        IEnumerable<(int, TimelineSource)> BrowseRows<T>(Func<T, string> display)
            where T : TypedRecord, ISheetRow<T>
        {
            var rows = gameData.GetSheet<T>();
            foreach (var id in rows.Keys.Order())
            {
                ct.ThrowIfCancellationRequested();
                string value;
                try
                {
                    value = display(rows[id]);
                }
                catch (Exception ex)
                    when (ex
                            is System.IO.InvalidDataException
                                or System.IO.IOException
                                or KeyNotFoundException
                                or ArgumentOutOfRangeException
                    )
                {
                    log?.Invoke($"{name} #{id}: {ex.Message}");
                    continue;
                }
                if (value.Length != 0 || typeof(T) == typeof(Xiv.StatusLoopVFX))
                    yield return (id, new TimelineSource(name, value, rows.IsInferred));
            }
        }
        var entries = name switch
        {
            nameof(Xiv.Action) => BrowseRows<Xiv.Action>(ActionName),
            nameof(Xiv.Emote) => BrowseRows<Xiv.Emote>(e =>
                Text(e.Name) is { Length: > 0 } n ? n
                : e.ActionTimelineIds.Any(key => key > 0) ? "Unnamed emote"
                : ""
            ),
            nameof(Xiv.ActionTimeline) => BrowseRows<Xiv.ActionTimeline>(r => Text(r.Key)),
            nameof(Xiv.MotionTimeline) => BrowseRows<Xiv.MotionTimeline>(r => Text(r.Filename)),
            nameof(Xiv.VFX) => BrowseRows<Xiv.VFX>(r => Text(r.Location)),
            nameof(Xiv.Omen) => BrowseRows<Xiv.Omen>(r =>
                Text(r.Path) is { Length: > 0 } path ? path : Text(r.PathAlly)
            ),
            nameof(Xiv.Channeling) => BrowseRows<Xiv.Channeling>(r => Text(r.File)),
            nameof(Xiv.WeaponTimeline) => BrowseRows<Xiv.WeaponTimeline>(r => Text(r.File)),
            nameof(Xiv.StatusLoopVFX) => BrowseRows<Xiv.StatusLoopVFX>(r => r.VFX_0Id.ToString()),
            _ => throw new ArgumentException($"Unknown timeline category {name}", nameof(name)),
        };
        foreach (var entry in entries)
            yield return entry;
    }

    ILookup<string, TimelineClip> Index(string root, CancellationToken ct)
    {
        if (actors.TryGetValue(root, out var index))
            return index;
        var clips = PapFile
            .FindClips(Packs, Paths("040000", ct), root, ct)
            .Select(x => new TimelineClip(x.Path, x.Clip.Name));
        if (actors.Count >= 4)
            actors.Clear();
        return actors[root] = clips.ToLookup(clip => clip.Clip!, StringComparer.OrdinalIgnoreCase);
    }

    public TimelineClip[] ResolveAction(
        int id,
        string? model = null,
        CancellationToken ct = default
    ) => Resolve(new("Action", ""), id, model, ct);

    public TimelineClip[] Resolve(
        TimelineSource source,
        int id,
        string? model,
        CancellationToken ct
    )
    {
        string root = "chara/human/c0101/animation/a0001/";
        if (model != null)
        {
            var segments = model.Split('/');
            if (
                segments.Length >= 3
                && segments[0] == "chara"
                && segments[1] is "monster" or "demihuman" or "human" or "weapon"
            )
                root = string.Join("/", segments.Take(3)) + "/animation/a0001/";
        }
        if (source.Kind == "WeaponTimeline" && !root.StartsWith("chara/weapon/"))
            root = "chara/weapon/";
        var result = new List<TimelineClip>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        void Add(
            string path,
            string label,
            string? clip = null,
            string timeline = "",
            int frame = 0,
            EffectPlacement? placement = null,
            int frames = 0,
            MotionTiming? timing = null
        )
        {
            if (
                seen.Add($"{label}#{path}#{clip}#{timeline}#{frame}#{placement}#{frames}")
                && Packs.FileExists(path)
            )
                result.Add(
                    new(
                        path,
                        clip,
                        timeline == "" ? label : $"{label} · {frame}f",
                        timeline,
                        frame,
                        placement,
                        frames
                    )
                    {
                        Timing = timing,
                        Stage = label,
                    }
                );
        }
        string ActorRoot(string key)
        {
            var parts = key.Split('/');
            if (
                parts.Length >= 3
                && parts[0] is "mon_sp" or "mount_sp"
                && parts[1].Length == 5
                && parts[1][0] is 'm' or 'd'
                && ushort.TryParse(parts[1].AsSpan(1), out _)
            )
            {
                string folder = parts[1][0] == 'm' ? "monster" : "demihuman";
                return $"chara/{folder}/{parts[1]}/animation/a0001/";
            }
            return key.StartsWith("weapon/") && !root.StartsWith("chara/weapon/")
                ? "chara/weapon/"
                : root;
        }
        void Motion(
            string name,
            string label,
            string key = "",
            int frame = 0,
            int frames = 0,
            MotionTiming? timing = null
        )
        {
            if (name == "")
                return;
            if (name.EndsWith(".pap", StringComparison.OrdinalIgnoreCase))
            {
                var path = name.ToLowerInvariant();
                Add(
                    path.StartsWith("chara/") ? path : ActorRoot(key) + "bt_common/" + path,
                    label,
                    null,
                    key,
                    frame,
                    frames: frames,
                    timing: timing
                );
                return;
            }
            string weapon = key.Split('/').FirstOrDefault(x => x.StartsWith("bt_")) ?? "bt_common";
            string actor = ActorRoot(key);
            if (actor.StartsWith("chara/monster/") || actor.StartsWith("chara/demihuman/"))
            {
                var bank = actor + "bt_common/" + key + ".pap";
                if (
                    Packs.TryGetFile(bank, out var pap)
                    && PapFile.ReadClips(pap.GetData()).Any(c => c.Name == name)
                )
                {
                    Add(bank, label, name, key, frame, frames: frames, timing: timing);
                    return;
                }
            }
            if (actor.StartsWith("chara/weapon/w"))
            {
                var bank = actor + "wp_common/resident/weapon.pap";
                if (
                    Packs.TryGetFile(bank, out var pap)
                    && PapFile.ReadClips(pap.GetData()).Any(c => c.Name == name)
                )
                {
                    Add(bank, label, name, key, frame, frames: frames, timing: timing);
                    return;
                }
            }
            var candidates = Index(actor, ct)[name];
            // A TMB key often identifies the PAP even without a community path database.
            if (key.Length != 0 && !candidates.Any())
                candidates = PapFile
                    .FindClips(
                        Packs,
                        [actor + weapon + "/" + key + ".pap", actor + "bt_common/" + key + ".pap"],
                        actor,
                        ct
                    )
                    .Where(x =>
                        string.Equals(x.Clip.Name, name, StringComparison.OrdinalIgnoreCase)
                    )
                    .Select(x => new TimelineClip(x.Path, x.Clip.Name));
            foreach (
                var c in candidates
                    .OrderByDescending(c =>
                        c.Path.StartsWith(root + weapon + "/")
                        && c.Path.EndsWith("/" + key + ".pap")
                    )
                    .ThenByDescending(c => key != "" && c.Path.EndsWith("/" + key + ".pap"))
            )
                Add(c.Path, label, name, key, frame, frames: frames, timing: timing);
        }
        void Fx(string name, string folder, string label)
        {
            if (name == "")
                return;
            string p = name.ToLowerInvariant();
            if (!p.StartsWith("vfx/"))
                p = $"vfx/{folder}/eff/" + p;
            Add(p.EndsWith(".avfx") ? p : p + ".avfx", label);
        }
        void Vfx(int id, string label)
        {
            if (id > 0)
                Fx(Text(Optional<Xiv.VFX>(id)?.Location), "common", label);
        }
        void Omen(int id)
        {
            if (id <= 0)
                return;
            var omen = Optional<Xiv.Omen>(id);
            Fx(Text(omen?.Path), "omen", "Omen");
            Fx(Text(omen?.PathAlly), "omen", "Ally");
        }
        VisibilityCue[] visibility = [];
        var scanned = new HashSet<(string Key, string Stage)>();
        void Timeline(string key, string label)
        {
            key = key.ToLowerInvariant();
            if (key == "" || !scanned.Add((key, label)))
                return;
            int before = result.Count;
            if (AssetInspector.ReadActionTimeline(Packs, key) is { } timeline)
            {
                if (label == "Action")
                    visibility = timeline.Visibility;
                foreach (var evt in timeline.Events)
                {
                    var (type, value, time, duration, placement) = evt;
                    ct.ThrowIfCancellationRequested();
                    if (type == TimelineReferenceKind.Motion)
                        Motion(value, label, key, time, duration, evt.Timing);
                    if (
                        type == TimelineReferenceKind.Effect
                        && value.EndsWith(".avfx", StringComparison.OrdinalIgnoreCase)
                    )
                        Add(value.ToLowerInvariant(), label, null, key, time, placement, duration);
                }
            }
            if (!result.Skip(before).Any(c => c.IsMotion))
                Add(ActorRoot(key) + "bt_common/" + key + ".pap", label, null, key);
        }
        void ActionTimeline(int id, string label)
        {
            if (id <= 0)
                return;
            int first = result.Count;
            var row = Optional<Xiv.ActionTimeline>(id);
            Timeline(Text(row?.Key), label);
            try
            {
                if (
                    row?.WeaponTimelineId is > 0 and var weapon
                    && Text(Optional<Xiv.WeaponTimeline>(weapon)?.File) is { Length: > 0 } file
                )
                    for (int i = first; i < result.Count; i++)
                        result[i] = result[i] with { WeaponKey = file };
            }
            catch (Exception e) when (e is not (OperationCanceledException or OutOfMemoryException))
            {
                log?.Invoke(e.Message);
            }
        }
        Xiv.Action? action = null;
        switch (source.Kind)
        {
            case "file":
                if (source.Value.StartsWith("chara/action/") && source.Value.EndsWith(".tmb"))
                    Timeline(source.Value[13..^4], "Timeline");
                else
                    Add(source.Value, "");
                break;
            case "Action":
                action = Optional<Xiv.Action>(id);
                if (action == null)
                    break;
                var ids = action.TimelineIds(gameData.TryGetSheet<Xiv.ActionCastTimeline>());
                ActionTimeline(ids.Action, "Action");
                ActionTimeline(ids.Cast, "Cast");
                Vfx(ids.CastVfx, "Cast");
                Vfx(Optional<Xiv.ActionCastVFX>(action.VFXId)?.VFXId ?? 0, "Cast");
                ActionTimeline(ids.Hit, "Hit");
                Omen(action.OmenId);
                Omen(action.OmenAltId);
                break;
            case "Emote":
                if (Optional<Xiv.Emote>(id) is { } emote)
                {
                    var timelines = emote.ActionTimelineIds;
                    for (int i = 0; i < timelines.Count; i++)
                        ActionTimeline(timelines[i], $"Emote {i + 1}");
                }
                break;
            case "ActionTimeline":
                ActionTimeline(id, source.Kind);
                break;
            case "WeaponTimeline":
                Timeline(source.Value, source.Kind);
                break;
            case "MotionTimeline":
                Motion(source.Value, "Motion");
                break;
            case "VFX":
                Vfx(id, "VFX");
                break;
            case "Channeling":
                Fx(source.Value, "channeling", "Channeling");
                break;
            case "Omen":
                Omen(id);
                break;
            case "StatusLoopVFX":
                if (Optional<Xiv.StatusLoopVFX>(id) is { } status)
                {
                    int[] effects =
                    [
                        status.VFX_0Id,
                        status.VFX_1Id,
                        status.VFX_2Id,
                        status.VFX_3Id,
                    ];
                    for (int i = 0; i < effects.Length; i++)
                        Vfx(effects[i], $"Loop {i + 1}");
                }
                break;
        }
        if (action is { CanTargetHostile: false })
        {
            bool self = action.Range == 0;
            const bool friendly = true;
            result = result.Select(c => c with { Self = self, Friendly = friendly }).ToList();
        }
        var options = result.OrderByDescending(c => c.IsMotion).ToArray();
        if (source.Kind is not ("Action" or "ActionTimeline" or "file"))
            return options;
        // Multiple PAPs at the same frame are usually weapon variants. Never append
        // those as extra steps or drive the caster with a target hit reaction.
        var phases = options
            .Where(c => c.IsMotion && c.Stage != "Hit")
            .GroupBy(c => (c.Stage, c.Frame))
            .Select(group => group.First())
            .OrderBy(c => c.Stage == "Cast" ? 0 : 1)
            .ThenBy(c => c.Frame)
            .ToList();
        if (phases.Count == 0)
            return options;
        var cast = phases.FirstOrDefault(c => c.Stage == "Cast");
        int castFrames =
            cast != null && source.Kind == "Action"
                ? Math.Clamp((int)(action?.Cast100ms ?? 0), 0, 1200) * 3
                : 0;
        if (cast != null && castFrames == 0)
        {
            phases.RemoveAll(c => c.Stage == "Cast");
            cast = null;
        }
        if (cast != null && castFrames > 0 && cast.Clip?.EndsWith("_1") == true)
        {
            string loop = cast.Clip[..^1] + "2lp";
            var candidate = Index(root, ct)[loop].FirstOrDefault(c => c.Path == cast.Path);
            if (
                candidate != null
                && cast.Frames > 0
                && cast.Frame + cast.Frames < castFrames
                && !phases.Any(c => c.Stage == "Cast" && c.Frame > cast.Frame)
            )
            {
                phases.Insert(
                    1,
                    cast with
                    {
                        Clip = loop,
                        Frame = cast.Frame + cast.Frames,
                        Frames = 0,
                        Timing = null,
                        Inferred = true,
                    }
                );
                // Some casts reference the loop again at release. Look only in
                // the same PAP for a matching recovery, leaving raw events selectable.
                var last = phases[^1];
                if (
                    last.Stage == "Action"
                    && last.Clip == loop
                    && last.Path == cast.Path
                    && last.Frames > 0
                )
                {
                    var end = new[]
                    {
                        cast.Clip[..^1] + "3",
                        cast.Clip[..^1] + "3b",
                    }.FirstOrDefault(name => Index(root, ct)[name].Any(c => c.Path == cast.Path));
                    if (end != null)
                    {
                        // Release FX and the matching recovery share a cue. Replaying the
                        // cast loop here would postpone the gesture until after the flash.
                        var recovery = last with
                        {
                            Clip = end,
                            Frames = 0,
                            Timing = null,
                            Inferred = true,
                        };
                        if (
                            options.Any(c =>
                                c.Stage == "Action" && c.IsEffect && c.Frame == last.Frame
                            )
                        )
                            phases[^1] = recovery;
                        else
                            phases.Add(recovery with { Frame = last.Frame + last.Frames });
                    }
                }
            }
        }
        if (phases.Count < 2)
            return options;
        var sequence = phases
            .Where(c => c.Stage != "Cast" || c.Frame < castFrames)
            .Concat(
                TimelineClip
                    .AlignedEffects(options)
                    .Where(c =>
                        c.Stage is "Cast" or "Action" or "Hit" or "Timeline" or "ActionTimeline"
                    )
            )
            .Select(c =>
                c.Stage == "Cast"
                    ? c with
                    {
                        CastFrames = castFrames,
                    }
                    : c with
                    {
                        Frame = c.Frame + castFrames,
                    }
            )
            .OrderBy(c => c.Frame)
            .ToArray();
        var first = sequence.First(c => c.IsMotion);
        if (first.Self && visibility.Length > 0)
        {
            first = first with
            {
                Visibility = visibility
                    .Select(v => v with { Frame = v.Frame + castFrames })
                    .ToArray(),
            };
            sequence[Array.FindIndex(sequence, c => c.IsMotion)] = first;
        }
        return [first with { Sequence = sequence, CastFrames = castFrames }, .. options];
    }
}
