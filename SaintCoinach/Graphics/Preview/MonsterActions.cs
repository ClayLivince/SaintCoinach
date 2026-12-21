#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using SaintCoinach.Ex;
using SaintCoinach.Inspection;

namespace SaintCoinach.Graphics.Preview;

using SaintCoinach.Graphics.Effect;

public sealed record ActionEffect(
    string Path,
    int Frame,
    EffectPlacement? Placement = null,
    int Frames = 0
);

public sealed record MonsterAction(
    int Id,
    string Name,
    string Timeline,
    string Motion,
    int Frame,
    ActionEffect[] Effects
)
{
    #region Properties

    public MotionTiming? Timing { get; init; }

    #endregion

    public override string ToString() =>
        $"{(Name.Length > 0 ? Name : Motion)}  ·  #{Id}  ·  {Timeline}  ·  {Effects.Length} FX";

    // Several PAPs on the same model can export an identically named clip.
    public bool MatchesFile(PapFile.MonsterAnimation clip)
    {
        string folder =
            Timeline.Split('/').ElementAtOrDefault(1)?.StartsWith('d') == true
                ? "demihuman/d"
                : "monster/m";
        string path = $"chara/{folder}{clip.ModelId:D4}/animation/a0001/bt_common/{Timeline}.pap";
        int split = path.LastIndexOf('/');
        if (clip.Entry is IO.IndexFile file)
            return file.FileKey == IO.Hash.Compute(path[(split + 1)..])
                && file.DirectoryKey == IO.Hash.Compute(path[..split]);
        return clip.Entry.FileKey == IO.Hash.Compute(path);
    }

    // Generic clip names such as cbbm_sp01 are shared by thousands of unrelated enemies.
    public static ILookup<(ushort Model, string Clip), MonsterAction> ByModel(
        ExCollection gameData,
        CancellationToken token
    )
    {
        var result = new List<(ushort Model, MonsterAction Action)>();
        foreach (var group in Read(gameData, token))
        foreach (var action in group)
        {
            var parts = action.Timeline.Split('/');
            if (
                parts.Length < 3
                || parts[0] is not ("mon_sp" or "mount_sp")
                || parts[1].Length != 5
                || parts[1][0] is not ('m' or 'd')
                || !ushort.TryParse(parts[1].AsSpan(1), out var model)
            )
                continue;
            result.Add((model, action));
        }
        return result.ToLookup(x => (x.Model, x.Action.Motion.ToLowerInvariant()), x => x.Action);
    }

    private static ILookup<string, MonsterAction> Read(
        ExCollection gameData,
        CancellationToken token
    )
    {
        var packs = gameData.Packs;
        var action = gameData.TryGetSheet<Xiv.Action>();
        var timelines = gameData.TryGetSheet<Xiv.ActionTimeline>();
        var cast = gameData.TryGetSheet<Xiv.ActionCastTimeline>();
        var routes = new Dictionary<int, List<(int Id, string Name)>>();
        var matches = new List<MonsterAction>();
        if (action != null && timelines != null)
        {
            foreach (int id in action.Keys)
            {
                token.ThrowIfCancellationRequested();
                if (!action.TryGetRow(id, out var row))
                    continue;
                var name = row.Name.ToString().Trim();
                void Link(int key)
                {
                    if (key <= 0)
                        return;
                    if (!routes.TryGetValue(key, out var refs))
                        routes[key] = refs = [];
                    if (refs.Count == 0 || refs[^1].Id != id)
                        refs.Add((id, name));
                }
                var ids = row.TimelineIds(cast);
                Link(ids.Action);
                Link(ids.Hit);
                Link(ids.Cast);
            }
            foreach (var (key, refs) in routes)
            {
                token.ThrowIfCancellationRequested();
                try
                {
                    if (!timelines.TryGetRow(key, out var row))
                        continue;
                    string path = row.Key.ToString().Trim().ToLowerInvariant();
                    if (AssetInspector.ReadActionTimeline(packs, path) is not { } timeline)
                        continue;
                    var commands = timeline.Events;
                    var effects = commands
                        .Where(c =>
                            c.Type == TimelineReferenceKind.Effect
                            && c.Value.EndsWith(".avfx", StringComparison.OrdinalIgnoreCase)
                        )
                        .Select(c => new ActionEffect(
                            c.Value.ToLowerInvariant(),
                            c.Frame,
                            c.Placement,
                            c.Duration
                        ))
                        .Distinct()
                        .Where(f => packs.FileExists(f.Path))
                        .OrderBy(f => f.Frame)
                        .ToArray();
                    if (
                        path.StartsWith("mount_sp/")
                        && !commands.Any(c => c.Type == TimelineReferenceKind.Motion)
                    )
                    {
                        var pieces = path.Split('/');
                        if (pieces.Length >= 3)
                        {
                            string folder = pieces[1].StartsWith('d') ? "demihuman" : "monster";
                            if (
                                packs.TryGetFile(
                                    $"chara/{folder}/{pieces[1]}/animation/a0001/bt_common/{path}.pap",
                                    out var pap
                                )
                            )
                                foreach (
                                    var clip in PapFile
                                        .ReadClips(pap.GetData())
                                        .Where(x => x.Index >= 0)
                                )
                                foreach (var link in refs)
                                    matches.Add(
                                        new(link.Id, link.Name, path, clip.Name, 0, effects)
                                    );
                        }
                    }
                    foreach (
                        var motion in commands
                            .Where(c =>
                                c.Type == TimelineReferenceKind.Motion && c.Value.Length > 0
                            )
                            .Distinct()
                    )
                    foreach (var link in refs)
                        matches.Add(
                            new(link.Id, link.Name, path, motion.Value, motion.Frame, effects)
                            {
                                Timing = motion.Timing,
                            }
                        );
                }
                catch (Exception e)
                    when (e
                            is System.IO.IOException
                                or System.IO.InvalidDataException
                                or ArgumentException
                                or NotSupportedException
                                or OverflowException
                    )
                {
                    continue;
                }
            }
        }
        return matches
            .OrderByDescending(x => x.Name.Length > 0)
            .ThenByDescending(x => x.Effects.Length > 0)
            .ThenBy(x => x.Id)
            .ToLookup(x => x.Motion, StringComparer.OrdinalIgnoreCase);
    }
}
