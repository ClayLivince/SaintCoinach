#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Threading;
using SaintCoinach.Ex;

namespace SaintCoinach.Inspection;

public sealed record CutsceneLine(int Start, string Key, string Speaker, TimelineCaption[] Captions)
{
    public float End(Language language)
    {
        int slot = language switch
        {
            Language.Japanese => 0,
            Language.English => 1,
            Language.German => 2,
            Language.French => 3,
            Language.ChineseSimplified => 4,
            Language.Korean => 6,
            Language.TraditionalChinese => 7,
            _ => -1,
        };
        if (
            slot < 0
            || slot >= Captions.Length
            || Captions[slot] is not { Enabled: not 0, Milliseconds: > 0 } caption
        )
            return float.PositiveInfinity;
        return Start + caption.Milliseconds * .03f;
    }
}

public sealed record CutsceneEffect(
    int Start,
    int End,
    uint Participant,
    string Path,
    TimelineItem Command,
    TimelineItem? Curves
)
{
    public Vector4 Tint(float frame)
    {
        float Channel(int code) =>
            Curves
                ?.Curves.FirstOrDefault(curve => curve.Target == 0 && curve.Channel == code)
                ?.Sample(frame - Start)
            ?? 1;
        return new(Channel(12), Channel(11), Channel(10), Math.Clamp(Channel(13), 0, 1));
    }
}

public sealed record CutsceneStreamingTrack(int Start, TimelineCommand.StreamingOrigin Command)
{
    public bool ActiveAt(float frame) =>
        Command is { Enabled: 1, Samples.Length: > 0, Step: > 0, Until: > 0 }
        && frame >= Start
        && frame - Start < Command.Until;

    public Vector3? Sample(float frame)
    {
        if (!ActiveAt(frame))
            return null;
        var samples = Command.Samples!;
        float position = Math.Min((frame - Start) / Command.Step!.Value, samples.Length - 1);
        int first = (int)position;
        var origin = Vector3.Lerp(
            samples[first],
            samples[Math.Min(first + 1, samples.Length - 1)],
            position - first
        );
        return float.IsFinite(origin.LengthSquared()) ? origin : null;
    }
}

public sealed record CutsceneSound(int Start, string Path, int Entry);

public sealed record CutsceneMotion(
    int Start,
    uint Participant,
    string Name,
    bool Face,
    float FirstFrame,
    int? Duration
)
{
    public float? LastFrame { get; init; }
    public bool IsBlink => Name.StartsWith("cfxb_", StringComparison.Ordinal);
    public bool IsLipSync => Name.StartsWith("cfxl_", StringComparison.Ordinal);
}

public sealed class CutsceneTracks
{
    #region Properties

    public CutsceneLine[] Lines { get; }
    public CutsceneMotion[] Motions { get; }
    public CutsceneCue[] NestedTimelines { get; }
    public CutsceneEffect[] Effects { get; }
    public CutsceneSound[] Sounds { get; }
    public CutsceneStreamingTrack[] Streaming { get; }
    public string? Sheet { get; }

    #endregion

    public CutsceneTracks(CutbFile cut, CutsceneSequence sequence)
    {
        Sheet = sequence.Sheet;
        string prefix = (Sheet?.Split('/').Last().ToUpperInvariant() ?? "") + "_";
        List<CutsceneLine> lines = [];
        List<CutsceneSound> sounds = [];
        List<CutsceneStreamingTrack> streaming = [];
        List<CutsceneEffect> effects = [];
        var activeCues = sequence.Cues.Where(cue => cue.Active).ToLookup(cue => cue.Node);
        foreach (var segment in sequence.Segments)
        {
            if (
                cut.Nodes[segment.Node].Content
                is not CutsceneContent.Timeline { File: var timeline }
            )
                continue;
            var segmentCues = activeCues[segment.Node];
            foreach (var cue in segmentCues)
            {
                if (
                    cue.Command.Instruction
                    is not TimelineCommand.CutsceneEffect { Path: { Length: > 0 } path } effect
                )
                    continue;
                var rig = timeline.Items.FirstOrDefault(x =>
                    x.Tag == "TMFC" && x.Id == effect.CurveId
                );
                effects.Add(
                    new(
                        cue.Start,
                        segment.Start + segment.Duration,
                        cue.Participant,
                        path,
                        cue.Command,
                        rig
                    )
                );
            }
            // Scene-wide commands are shared by actors and should fire only once.
            foreach (var cue in segmentCues.DistinctBy(entry => entry.Command.Offset))
            {
                var item = cue.Command;
                int start = cue.Start;
                if (item.Instruction is TimelineCommand.StreamingOrigin origin)
                    streaming.Add(new(start, origin));
                if (
                    item.Instruction is TimelineCommand.Subtitle
                    {
                        Key: { Length: > 0 } key
                    } subtitle
                )
                {
                    string name = key.StartsWith("TEXT_", StringComparison.Ordinal)
                        ? key[5..]
                        : key;
                    if (name.StartsWith(prefix, StringComparison.Ordinal))
                        name = name[prefix.Length..];
                    string speaker =
                        name.Split('_').FirstOrDefault(p => p.Any(c => !char.IsAsciiDigit(c)))
                        ?? "";
                    lines.Add(new(start, key, speaker, subtitle.Captions ?? []));
                }
                if (
                    item.Instruction
                        is TimelineCommand.Sound
                        {
                            Path: { Length: > 0 } path,
                            SoundIndex: int entry
                        }
                    && entry >= 0
                )
                    sounds.Add(new(start, path, entry));
            }
        }
        Lines = lines.OrderBy(x => x.Start).ToArray();
        Effects = effects.OrderBy(x => x.Start).ToArray();
        Streaming = streaming.OrderBy(track => track.Start).ToArray();
        Sounds = sounds.OrderBy(x => x.Start).ToArray();
        List<CutsceneMotion> motions = [];
        foreach (var cue in sequence.Cues)
        {
            if (cue.Active && MotionFor(cue.Command, cue.Start, cue.Participant) is { } motion)
                motions.Add(motion);
        }
        Motions = motions.ToArray();
        NestedTimelines = sequence
            .Cues.Where(cue =>
                cue.Active && cue.Command.Instruction is TimelineCommand.NestedTimeline
            )
            .ToArray();
    }

    private static CutsceneMotion? MotionFor(TimelineItem item, int start, uint participant)
    {
        string? name = item.Instruction switch
        {
            TimelineCommand.TimedMotion motion => motion.MotionPath,
            TimelineCommand.Motion40 motion => motion.MotionPath,
            TimelineCommand.Motion90 motion => motion.MotionPath,
            _ => null,
        };
        if (string.IsNullOrEmpty(name))
            return null;
        bool face =
            name.StartsWith("cfxf_", StringComparison.Ordinal)
            || name.StartsWith("f_", StringComparison.Ordinal)
            || name.StartsWith("cfxb_", StringComparison.Ordinal)
            || name.StartsWith("cfxl_", StringComparison.Ordinal);
        if (!face && name.StartsWith("cfx", StringComparison.Ordinal))
            return null;
        if (
            item.Instruction is TimelineCommand.TimedMotion { Flags: int flags } timed
            && (flags & 1) != 0
        )
            return new CutsceneMotion(
                start,
                participant,
                name,
                face,
                timed.AnimationStart ?? 0,
                item.Duration
            )
            {
                LastFrame = timed.AnimationEnd,
            };
        return new(start, participant, name, face, 0, item.Duration);
    }

    // A C002 sub-timeline runs on the parent actor. Only schedule direct motion
    // children here, keeping nested references and unknown branches inspectable.
    public CutsceneMotion[] ResolveMotions(
        IO.PackCollection packs,
        CancellationToken token,
        Action<string> log
    )
    {
        if (NestedTimelines.Length == 0)
            return Motions;
        var cache = new Dictionary<string, TmbFile>(StringComparer.OrdinalIgnoreCase);
        var motions = new List<CutsceneMotion>(Motions);
        foreach (var parent in NestedTimelines)
        {
            token.ThrowIfCancellationRequested();
            if (
                parent.Command.Instruction
                is not TimelineCommand.NestedTimeline { Path: { Length: > 0 } stem }
            )
                continue;
            string path = stem.EndsWith(".tmb", StringComparison.OrdinalIgnoreCase)
                ? stem
                : stem + ".tmb";
            try
            {
                if (!cache.TryGetValue(path, out var timeline))
                {
                    if (
                        !packs.TryGetFile(path, out var resource)
                        || resource.CommonHeader.Length > 48 << 20
                    )
                    {
                        log($"Missing or oversized nested timeline {path}");
                        continue;
                    }
                    cache.Add(path, timeline = TmbFile.Read(resource.GetData()));
                }
                foreach (var link in timeline.Reachable())
                {
                    if (link.Track.ConditionOffset != 0)
                        continue;
                    int elapsed = link.Command.Time.GetValueOrDefault();
                    if (parent.Command.Duration is > 0 and int length && elapsed >= length)
                        continue;
                    if (
                        MotionFor(link.Command, checked(parent.Start + elapsed), parent.Participant)
                        is not { } child
                    )
                        continue;
                    if (parent.Command.Duration is > 0 and int duration)
                        child = child with
                        {
                            Duration = Math.Min(duration - elapsed, child.Duration ?? int.MaxValue),
                        };
                    motions.Add(child);
                }
            }
            catch (Exception error)
                when (error
                        is System.IO.IOException
                            or System.IO.InvalidDataException
                            or OverflowException
                )
            {
                log($"{path}   {error.Message}");
            }
        }
        return motions.OrderBy(motion => motion.Start).ToArray();
    }

    // C114 drives streaming, independently of the camera. Rebuild the active
    // pass counters from intervals so backward seeks give the same result.
    public Vector3? StreamingOriginAt(float frame)
    {
        for (int index = Streaming.Length - 1; index >= 0; index--)
        {
            var track = Streaming[index];
            if (!track.ActiveAt(frame) || track.Command.Pass is not ushort pass)
                continue;
            if (pass != ushort.MaxValue)
            {
                if (track.Command.Passes is not ushort threshold)
                    continue;
                int active = 0;
                foreach (var candidate in Streaming)
                    if (candidate.Command.Pass == pass && candidate.ActiveAt(frame))
                        active++;
                if (active < threshold)
                    continue;
            }
            if (track.Sample(frame) is { } origin)
                return origin;
        }
        return null;
    }

    public IEnumerable<CutsceneSound> Audio(
        IO.PackCollection packs,
        string path,
        Language language,
        bool female = false
    )
    {
        foreach (var sound in Sounds)
            yield return sound;
        string? code = language switch
        {
            Language.Japanese => "ja",
            Language.English => "en",
            Language.German => "de",
            Language.French => "fr",
            Language.ChineseSimplified => "chs",
            Language.Korean => "ko",
            _ => null,
        };
        if (code == null)
            yield break;
        var slug = path.Split('/').ElementAtOrDefault(1) ?? "ffxiv";
        foreach (var line in Lines)
        {
            var key = line.Key.ToLowerInvariant().Split('_', 5);
            if (key.Length < 4 || key[1].Length < 6 || key[2].Length == 0 || key[3].Length == 0)
                continue;
            foreach (string sex in female ? new[] { "f", "m" } : new[] { "m", "f" })
            {
                string name =
                    $"cut/{slug}/sound/{key[1][..6]}/{key[1]}_{key[2]}/vo_{key[1]}_{key[2]}_{key[3]}_{sex}_{code}.scd";
                if (!packs.FileExists(name))
                    continue;
                yield return new(line.Start, name, 0);
                break;
            }
        }
    }

    public CutsceneLine? LineAt(float frame, Language language)
    {
        var line = Lines.LastOrDefault(x => x.Start <= frame);
        return line != null && frame < line.End(language) ? line : null;
    }

    public Dictionary<string, string> Dialogue(ExCollection gameData, CancellationToken token)
    {
        Dictionary<string, string> result = new(StringComparer.Ordinal);
        if (string.IsNullOrEmpty(Sheet) || Lines.Length == 0)
            return result;
        if (!gameData.Reader.SheetExists(Sheet))
            return result;
        var data = gameData.GetRawSheet(Sheet);
        if (data.Header.ColumnCount < 2)
            return result;
        foreach (int id in data.Keys)
        {
            token.ThrowIfCancellationRequested();
            var row = data[id];
            if (row.GetRaw(0)?.ToString() is string { Length: > 0 } key)
                result[key] = row.GetRaw(1)?.ToString() ?? "";
        }
        return result;
    }
}
