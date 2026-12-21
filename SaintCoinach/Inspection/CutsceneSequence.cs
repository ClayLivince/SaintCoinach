// Camera conventions adapted from XIViewer cutb/play.rs (see licenses/XIViewer.txt).
#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace SaintCoinach.Inspection;

public enum CutsceneCommandKind
{
    Unreachable,
    UnresolvedCondition,
    UnknownLayout,
    MissingActor,
    Scene,
    Placement,
    Resource,
    Unhandled,
}

public sealed record CutsceneTimelineError(int Node, int Offset, string Reason);

public sealed record CutsceneCommandStatus(
    int Node,
    int Offset,
    string Tag,
    int References,
    int Conditional,
    CutsceneCommandKind Status
);

// A preview choice identifies a predicate within one CUTB timeline, never
// a process-wide quest flag. TMTR offsets alone are relative to each track.
public sealed record CutsceneBranch(
    int Node,
    int TrackOffset,
    short? TrackId,
    int TrackCount,
    TimelineCondition[] Conditions
);

public sealed record CutsceneSegment(int Node, int Start, int Duration, bool ConditionalPreview);

public sealed record CutsceneShot(
    int Node,
    int Start,
    int Duration,
    TimelineItem Command,
    TimelineItem? Rig
);

public sealed record CutsceneCue(
    int Node,
    int Start,
    uint Participant,
    TimelineItem Track,
    TimelineItem Command
)
{
    public bool Active { get; init; }
    internal TimelineTransform? Transform { get; init; }
}

public sealed record CutsceneActor(
    Matrix4x4 World,
    float Opacity,
    int[]? PartFilter,
    float PartOpacity,
    bool WeaponVisible,
    Vector4 Tint
);

public sealed record CutsceneCamera(
    Vector3 Eye,
    Vector3 Forward,
    Vector3 Up,
    float VerticalFov,
    float Near,
    float Far
)
{
    public Matrix4x4 View => Matrix4x4.CreateLookTo(Eye, Forward, Up);
}

public sealed class CutsceneSequence
{
    #region Fields

    private readonly CutbFile file;
    public const int FramesPerSecond = 30;

    #endregion
    #region Properties

    public CutsceneBranch[] Branches { get; }
    public CutsceneBranch? SelectedBranch { get; }
    public CutsceneTimelineError[] TimelineErrors { get; }
    public CutsceneCommandStatus[] Commands { get; }
    public CutsceneTracks Tracks { get; }
    public CutsceneSegment[] Segments { get; }
    public CutsceneShot[] Shots { get; }
    public CutsceneCue[] Cues { get; }
    public CutsceneParticipant[] Participants { get; }
    public CutsceneResource[] Resources { get; }
    public CutsceneScene? Scene { get; }
    public string? Sheet { get; }
    public string? LevelPath { get; }
    public bool UsesControlGraph { get; }
    public int Duration { get; }

    #endregion

    public static string PathFor(string stem) => Normalize(stem, "cut/", ".cutb");

    private static string Normalize(string value, string prefix, string suffix)
    {
        string path = value.Trim().Replace('\\', '/').Trim('/').ToLowerInvariant();
        if (path.Length == 0 || path.Contains("..") || path.Contains(':'))
            return "";
        if (!path.StartsWith(prefix, StringComparison.Ordinal))
            path = prefix + path;
        return path.EndsWith(suffix, StringComparison.Ordinal) ? path : path + suffix;
    }

    public CutsceneSequence Preview(CutsceneBranch? branch)
    {
        if (branch != null && !Branches.Contains(branch))
            throw new ArgumentException("Unknown CUTB preview branch", nameof(branch));
        return new(file, branch);
    }

    public CutsceneSequence(CutbFile cut)
        : this(cut, null) { }

    private CutsceneSequence(CutbFile cut, CutsceneBranch? selection)
    {
        file = cut;
        var branches = new List<CutsceneBranch>();
        var nodes = cut.Nodes.Select(n => n.Content);
        Participants = nodes
            .OfType<CutsceneContent.Participants>()
            .SelectMany(a => a.Items)
            .ToArray();
        Resources = nodes.OfType<CutsceneContent.Resources>().SelectMany(a => a.Items).ToArray();
        Scene = nodes.OfType<CutsceneScene>().FirstOrDefault();
        Sheet = nodes.OfType<CutsceneContent.Sheet>().FirstOrDefault()?.Name;
        if (Scene != null && Normalize(Scene.Level, "bg/", ".lvb") is { Length: > 0 } path)
            LevelPath = path;
        List<CutsceneTimelineError> errors = [];
        List<CutsceneSegment> segments = [];
        List<CutsceneShot> shots = [];
        List<CutsceneCue> cues = [];
        List<CutsceneCommandStatus> commands = [];
        var participants = Participants.Select(p => p.Id).ToHashSet();
        int offset = 0;
        foreach (var (n, node) in cut.Nodes.Index())
        {
            if (node.Content is CutsceneContent.InvalidTimeline invalid)
            {
                errors.Add(new(n, node.Offset, invalid.Reason));
                continue;
            }
            if (node.Content is not CutsceneContent.Timeline { File: var timeline })
                continue;
            var graph = timeline.Reachable().ToArray();
            // Match the complete instruction sequence, including operands, across
            // camera and actor tracks. Unknown predicates stay inactive until selected.
            var conditionalTracks = graph
                .Select(link => link.Track)
                .Where(track => track.ConditionOffset != 0)
                .DistinctBy(track => track.Offset)
                .ToArray();
            var activeOffsets = new HashSet<int>();
            foreach (
                var group in conditionalTracks.GroupBy(track => track, PredicateComparer.Instance)
            )
            {
                var track = group.First();
                var branch = new CutsceneBranch(
                    n,
                    track.Offset,
                    track.Id,
                    group.Count(),
                    track.Conditions
                );
                branches.Add(branch);
                if (selection?.Node != n || selection.TrackOffset != track.Offset)
                    continue;
                SelectedBranch = branch;
                foreach (var member in group)
                    activeOffsets.Add(member.Offset);
            }
            bool Active(TimelineItem track) =>
                track.ConditionOffset == 0 || activeOffsets.Contains(track.Offset);
            var references = graph.ToLookup(x => x.Command.Offset);
            var transforms = new Dictionary<int, TimelineTransform>();
            foreach (
                var rig in timeline.Items.Where(item => item.Tag == "TMFC" && item.TargetCount == 1)
            )
            {
                if (rig.Id is not short id)
                    continue;
                var transform = new TimelineTransform();
                transform.Bind(rig.Curves);
                if (transform.HasChannels)
                    transforms.TryAdd(id, transform);
            }
            foreach (var cmd in timeline.Items.Where(item => item.IsCommand))
            {
                var links = references[cmd.Offset];
                int count = links.Count(),
                    conditional = links.Count(x => x.Track.ConditionOffset != 0);
                var status =
                    count == 0 ? CutsceneCommandKind.Unreachable
                    : !links.Any(link => Active(link.Track))
                        ? CutsceneCommandKind.UnresolvedCondition
                    : cmd.Instruction is TimelineCommand.TransformCurve transform
                    && (
                        transform.Placement != 7
                        || transform.CurveId is not int curveId
                        || !transforms.ContainsKey(curveId)
                    )
                        ? CutsceneCommandKind.Unhandled
                    : ClassifyCommand(
                        cmd.Instruction,
                        links.Any(link =>
                            Active(link.Track)
                            && link.Actor.Participant is uint id
                            && participants.Contains(id)
                        )
                    );
                commands.Add(new(n, node.Offset + cmd.Offset, cmd.Tag, count, conditional, status));
            }
            // XIViewer schedules CUTB using command time. Keep TMTR time on each
            // cue, as it can have a separate origin in standalone action timelines.
            foreach (var (actor, track, command) in graph)
            {
                if (actor.Participant is uint participant)
                    cues.Add(
                        new(
                            n,
                            checked(offset + command.Time.GetValueOrDefault()),
                            participant,
                            track,
                            command
                        )
                        {
                            Active = Active(track),
                            // Placement 7 has a single full TRS target in the sampled CUTBs.
                            Transform = command.Instruction
                                is TimelineCommand.TransformCurve
                                {
                                    Placement: 7,
                                    CurveId: int curveId
                                }
                                ? transforms.GetValueOrDefault(curveId)
                                : null,
                        }
                    );
            }

            var cameras = graph
                .Where(link =>
                    link.Command.Instruction
                        is TimelineCommand.Camera { Bindings: not null, CurveId: not null }
                )
                .ToArray();
            bool conditionalPreview =
                cameras.Length > 0 && cameras.All(link => !Active(link.Track));
            // A condition pointer is relative to its own track. Matching raw offsets
            // across tracks does not establish that their conditions are equivalent.
            var selectedCameras = conditionalPreview
                ? cameras.Where(link => link.Track.Offset == cameras[0].Track.Offset)
                : cameras.Where(link => Active(link.Track));
            int end = 0;
            foreach (
                var command in selectedCameras
                    .Select(link => link.Command)
                    .DistinctBy(item => item.Offset)
            )
            {
                if (command.Instruction is not TimelineCommand.Camera { CurveId: int curveId })
                    continue;
                int start = command.Time.GetValueOrDefault();
                int duration = Math.Max(0, command.Duration.GetValueOrDefault());
                var rig = timeline.Items.FirstOrDefault(item =>
                    item.Tag == "TMFC" && item.Id == curveId
                );
                shots.Add(new(n, checked(offset + start), duration, command, rig));
                end = Math.Max(end, checked(start + duration));
            }
            int span = Math.Max(
                1,
                timeline.Items.FirstOrDefault(i => i.Tag == "TMDH")?.Duration ?? end
            );
            segments.Add(new(n, offset, span, conditionalPreview));
            offset = checked(offset + span);
        }
        if (
            segments.Count > 0
            && CutsceneSchedule.Build(cut, segments, selection?.Node) is { } starts
            && segments.Any(segment => starts.ContainsKey(segment.Node))
        )
        {
            UsesControlGraph = true;
            var shift = segments
                .Where(segment => starts.ContainsKey(segment.Node))
                .ToDictionary(
                    segment => segment.Node,
                    segment => starts[segment.Node] - segment.Start
                );
            segments = segments
                .Where(segment => starts.ContainsKey(segment.Node))
                .Select(segment => segment with { Start = starts[segment.Node] })
                .OrderBy(segment => segment.Start)
                .ToList();
            shots = shots
                .Where(shot => shift.ContainsKey(shot.Node))
                .Select(shot => shot with { Start = checked(shot.Start + shift[shot.Node]) })
                .ToList();
            cues = cues.Where(cue => shift.ContainsKey(cue.Node))
                .Select(cue => cue with { Start = checked(cue.Start + shift[cue.Node]) })
                .ToList();
            offset = segments.Max(segment => checked(segment.Start + segment.Duration));
        }
        Duration = offset;
        Branches = branches.ToArray();
        TimelineErrors = errors.ToArray();
        Segments = segments.ToArray();
        Shots = shots.OrderBy(shot => shot.Start).ToArray();
        Cues = cues.OrderBy(c => c.Start).ToArray();
        Commands = commands.ToArray();
        Tracks = new(cut, this);
    }

    private sealed class PredicateComparer : IEqualityComparer<TimelineItem>
    {
        internal static readonly PredicateComparer Instance = new();

        public bool Equals(TimelineItem? left, TimelineItem? right) =>
            ReferenceEquals(left, right)
            || (
                left != null
                && right != null
                && left.Conditions.Length > 0
                && left.Conditions.AsSpan().SequenceEqual(right.Conditions)
            );

        public int GetHashCode(TimelineItem track)
        {
            if (track.Conditions.Length == 0)
                return track.Offset;
            HashCode hash = new();
            foreach (var condition in track.Conditions)
                hash.Add(condition);
            return hash.ToHashCode();
        }
    }

    private static CutsceneCommandKind ClassifyCommand(TimelineCommand? command, bool hasActor) =>
        command switch
        {
            null => CutsceneCommandKind.UnknownLayout,
            TimelineCommand.Camera
            or TimelineCommand.Subtitle
            or TimelineCommand.Sound
            or TimelineCommand.StreamingOrigin => CutsceneCommandKind.Scene,
            _ when !hasActor => CutsceneCommandKind.MissingActor,
            TimelineCommand.Transform
            or TimelineCommand.TransformCurve
            or TimelineCommand.ActorColor
            or TimelineCommand.WeaponVisibility
            or TimelineCommand.Visibility
            or TimelineCommand.Fade => CutsceneCommandKind.Placement,
            TimelineCommand.NestedTimeline
            or TimelineCommand.TimedMotion
            or TimelineCommand.Motion40
            or TimelineCommand.Motion90
            or TimelineCommand.CutsceneEffect => CutsceneCommandKind.Resource,
            _ => CutsceneCommandKind.Unhandled,
        };

    public CutsceneShot? ShotAt(float frame) => Shots.LastOrDefault(shot => shot.Start <= frame);

    static Matrix4x4 Transform(Vector3 t, Vector3 r, Vector3 scale) =>
        Matrix4x4.CreateScale(scale)
        * Matrix4x4.CreateRotationX(r.X)
        * Matrix4x4.CreateRotationY(r.Y)
        * Matrix4x4.CreateRotationZ(r.Z)
        * Matrix4x4.CreateTranslation(t);

    // Evaluate from the initial placement on each seek. Unresolved conditional tracks stay inspectable.
    public CutsceneActor ActorAt(CutsceneParticipant actor, float frame)
    {
        var world = Transform(actor.Position, actor.Rotation, actor.Scale);
        if (
            actor.Kind == LayerKind.HelperObject
            && actor.Instance.Data
                is LayerData.HelperObject
                {
                    Kind: not (8 or 9 or 10 or 16),
                    Placement: { } placement
                }
            && (placement.Flags & 1) != 0
        )
            world = Transform(placement.Position, placement.Rotation, placement.Scale);
        bool visible = true,
            weaponVisible = true;
        var tint = Vector4.One;
        float opacity = 1,
            part = 1;
        int[]? filter = null;
        foreach (var cue in Cues)
        {
            if (cue.Start > frame)
                break;
            if (
                cue.Participant != actor.Id
                || !cue.Active
                || cue.Command.Instruction is not { } command
            )
                continue;
            switch (command)
            {
                case TimelineCommand.Transform
                {
                    Translation: { } position,
                    Rotation: { } rotation,
                    Scale: { } scale
                }:
                    world = Transform(position, rotation, scale);
                    break;
                case TimelineCommand.TransformCurve when cue.Transform is { } transform:
                    float localFrame = frame - cue.Start;
                    if (cue.Command.Duration is >= 0 and int duration)
                        localFrame = Math.Min(localFrame, duration);
                    world = transform.Sample(localFrame);
                    break;
                case TimelineCommand.ActorColor
                {
                    Color1: [var red, var green, var blue, var alpha],
                    Color2: [var endRed, var endGreen, var endBlue, var endAlpha]
                } color:
                    float fraction = color.Duration is > 0 and int frames
                        ? Math.Clamp((frame - cue.Start) / frames, 0, 1)
                        : 1;
                    var interpolated = Vector4.Lerp(
                        new(red, green, blue, alpha),
                        new(endRed, endGreen, endBlue, endAlpha),
                        fraction
                    );
                    if (float.IsFinite(interpolated.LengthSquared()))
                        tint = Vector4.Max(Vector4.Zero, interpolated);
                    break;
                case TimelineCommand.WeaponVisibility { Enabled: 1, VisibilityValue: short value }:
                    weaponVisible = value != 0;
                    break;
                case TimelineCommand.Visibility { VisibilityValue: int visibility }:
                    visible = (visibility & 255) != 0;
                    // A later explicit show ends any previous whole-body fade.
                    if (visible)
                        opacity = 1;
                    break;
                case TimelineCommand.Fade
                {
                    FadeTime: int fadeTime,
                    StartVisibility: float from,
                    EndVisibility: float to
                } transition:
                    int span = fadeTime & 65535;
                    float fade = float.Lerp(
                        from,
                        to,
                        span == 0 ? 1 : Math.Clamp((frame - cue.Start) / span, 0, 1)
                    );
                    if (transition.Filter is int[] mask && mask.Any(x => x != 0))
                    {
                        filter = mask;
                        part = fade;
                    }
                    else
                        opacity = fade;
                    break;
            }
        }
        return new(
            world,
            visible ? Math.Clamp(opacity * tint.W, 0, 1) : 0,
            filter,
            Math.Clamp(part, 0, 1),
            weaponVisible,
            tint
        );
    }

    // Keep authored time intact, including lead-in audio and animation before C004.
    public CutsceneCamera PreviewCamera(
        float frame,
        out string source,
        Func<uint, uint, float, Vector3?>? attachment = null
    )
    {
        source = "Shot";
        if (CameraAt(frame, attachment) is { } current)
            return current;
        source = "Held shot";
        foreach (var shot in Shots.Reverse())
            if (shot.Start <= frame && CameraAt(shot.Start, attachment) is { } previous)
                return previous;
        source = "First available shot";
        foreach (var shot in Shots)
            if (shot.Start > frame && CameraAt(shot.Start, attachment) is { } next)
                return next;
        source = "Actor overview";
        var subject =
            Participants.FirstOrDefault(participant =>
                participant.Kind == LayerKind.HelperObject
                && participant.Instance.Data is LayerData.HelperObject { Kind: 2 }
            )
            ?? Participants.FirstOrDefault(participant =>
                participant.Kind == LayerKind.HelperObject
            )
            ?? Participants.FirstOrDefault();
        var center =
            subject != null
                ? ActorAt(subject, frame).World.Translation
                : Scene?.Origin ?? Vector3.Zero;
        if (!float.IsFinite(center.LengthSquared()))
            center = Vector3.Zero;
        var direction = Vector3.Normalize(new Vector3(0, -.2f, -1));
        return new(
            center + Vector3.UnitY - direction * 5,
            direction,
            Vector3.UnitY,
            .96f,
            .05f,
            5000
        );
    }

    public CutsceneCamera? CameraAt(
        float frame,
        Func<uint, uint, float, Vector3?>? attachment = null
    )
    {
        if (ShotAt(frame) is not { Rig: { } rig } shot)
            return null;
        if (shot.Command.Instruction is not TimelineCommand.Camera { Bindings: { } ids } camera)
            return null;
        float time = frame - shot.Start;
        var targets = rig
            .Curves.Where(curve => curve.Target != 255)
            .DistinctBy(curve => curve.Target)
            .OrderBy(curve => curve.Target)
            .ToArray();
        float Value(byte target, int channel) =>
            rig.Curves.FirstOrDefault(curve => curve.Target == target && curve.Channel == channel)
                ?.Sample(time)
            ?? 0;
        Vector3? Position(int role)
        {
            if (targets.LastOrDefault(curve => curve.Role == role) is not { } target)
                return null;
            var seen = new HashSet<byte>();
            return World(target)?.Translation;

            Matrix4x4? World(TimelineCurve item)
            {
                byte id = item.Target;
                if (!seen.Add(id))
                    return null;
                var parent = Matrix4x4.Identity;
                if (item.Parent is byte parentId)
                {
                    var parentTarget = targets.FirstOrDefault(curve => curve.Target == parentId);
                    if (parentTarget == null || World(parentTarget) is not { } parentWorld)
                        return null;
                    parent = parentWorld;
                }
                int slot = item.Role switch
                {
                    1 => 0,
                    2 => 6,
                    3 => 11,
                    _ => -1,
                };
                if (
                    slot >= 0
                    && slot + 3 < ids.Length
                    && targets.First(curve => curve.Role == item.Role).Target == id
                )
                {
                    var actor = Participants.FirstOrDefault(participant =>
                        participant.Id == ids[slot]
                    );
                    if (actor == null)
                    {
                        slot += 2;
                        actor = Participants.FirstOrDefault(participant =>
                            participant.Id == ids[slot]
                        );
                    }
                    if (actor != null)
                    {
                        float anchorFrame = ids[5] == 1 ? shot.Start : frame;
                        var anchor = ActorAt(actor, anchorFrame).World;
                        if (attachment?.Invoke(actor.Id, ids[slot + 1], anchorFrame) is { } offset)
                            anchor.Translation = Vector3.Transform(offset, anchor);
                        if (item.Role == 1 && ids[4] != 1)
                            parent = anchor;
                        else
                            parent.Translation = anchor.Translation;
                    }
                }
                Vector3 Triple(int k) => new(Value(id, k), Value(id, k + 1), Value(id, k + 2));
                return Transform(Triple(0), Triple(3) * (MathF.PI / 180), Vector3.One) * parent;
            }
        }
        if (
            Position(2) is not { } eye
            || Position(3) is not { } aim
            || !(Vector3.DistanceSquared(eye, aim) > 1e-10f)
        )
            return null;
        var forward = Vector3.Normalize(aim - eye);
        var up = Position(4) - eye ?? Vector3.UnitY;
        if (Vector3.Cross(up, forward).LengthSquared() < 1e-10f)
            up = MathF.Abs(forward.Y) < .99f ? Vector3.UnitY : Vector3.UnitX;
        up = Vector3.Transform(
            Vector3.Normalize(up),
            Quaternion.CreateFromAxisAngle(forward, Value(255, 53) * (MathF.PI / 180))
        );
        float focal = Value(255, 52);
        float fov = focal > 0 ? 2 * MathF.Atan(7.00151f / focal) : 55 * MathF.PI / 180;
        float near = camera.NearPlane ?? 0,
            far = camera.FarPlane ?? 0;
        if (!float.IsFinite(forward.LengthSquared() + up.LengthSquared() + eye.LengthSquared()))
            return null;
        if (!float.IsFinite(near) || near <= 0)
            near = .06f;
        if (!float.IsFinite(far) || far <= near)
            far = Math.Max(1000, near * 2);
        return fov is > 0 and < MathF.PI && float.IsFinite(far)
            ? new(eye, forward, up, fov, near, far)
            : null;
    }
}
