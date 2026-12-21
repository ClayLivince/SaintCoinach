using System.Buffers.Binary;
using System.Numerics;
using SaintCoinach.Graphics.Scene;
using SaintCoinach.Inspection;

internal static class CutsceneChecks
{
    public static void VerifyTimelineIsolation(byte[] sample)
    {
        var file = CutbFile.Read(sample);
        var sequence = new CutsceneSequence(file);
        VerifyPlayback(sequence);
        VerifyTangentFrame();
        var firstSegment = sequence.Segments.First();
        var firstNode = file.Nodes[firstSegment.Node];
        var damaged = sample.ToArray();
        BinaryPrimitives.WriteInt32LittleEndian(damaged.AsSpan(firstNode.Offset + 4), 4);
        var recovered = new CutsceneSequence(CutbFile.Read(damaged));
        Require(
            recovered.TimelineErrors.Single().Offset == firstNode.Offset,
            "Invalid timeline offset"
        );
        Require(
            recovered
                .Segments.Select(segment => segment.Node)
                .SequenceEqual(sequence.Segments.Skip(1).Select(segment => segment.Node)),
            "Sibling timeline lost"
        );
        Require(
            recovered.Duration == sequence.Duration - firstSegment.Duration,
            "Invalid segment duration"
        );

        var shot = sequence.Shots.First();
        var timeline = ((CutsceneContent.Timeline)file.Nodes[shot.Node].Content).File;
        var camera = timeline.Reachable().First(link => link.Command == shot.Command);
        int actorIndex = Array.IndexOf(timeline.Items, camera.Actor);
        int trackIndex = Array.IndexOf(timeline.Items, camera.Track);
        int listIndex = Array.FindIndex(
            timeline.Items,
            item => item.Tag == "TMAL" && item.References.Contains(camera.Actor.Id!.Value)
        );
        var list = timeline.Items[listIndex];
        int spare = Array.FindIndex(timeline.Items, item => item.Tag == "TMFC");
        var original = timeline.Items[spare];
        timeline.Items[spare] = timeline.Items[actorIndex] with { Id = 32000, Participant = 50000 };
        timeline.Items[listIndex] = list with { References = [.. list.References, 32000] };
        timeline.Items[trackIndex] = camera.Track with { Time = 7 };
        var shared = new CutsceneSequence(file);
        var sharedCues = shared.Cues.Where(cue => cue.Command == shot.Command).ToArray();
        Require(
            sharedCues.Select(cue => cue.Participant).Distinct().Count() == 2,
            "Shared instruction"
        );
        Require(
            sharedCues.All(cue => cue.Track.Time == 7 && cue.Start == shot.Start),
            "Track time origin"
        );
        Require(
            shared.Shots.Count(entry => entry.Command == shot.Command) == 1,
            "Duplicate camera"
        );
        timeline.Items[spare] = original;
        timeline.Items[listIndex] = list;
        timeline.Items[trackIndex] = camera.Track;

        var cameraTracks = timeline
            .Reachable()
            .Where(link => link.Command.Instruction is TimelineCommand.Camera)
            .Select(link => link.Track)
            .Distinct()
            .ToArray();
        foreach (var track in cameraTracks)
            timeline.Items[Array.IndexOf(timeline.Items, track)] = track with
            {
                ConditionOffset = 12,
            };
        var preview = new CutsceneSequence(file);
        Require(
            preview.Segments.Single(entry => entry.Node == shot.Node).ConditionalPreview,
            "Unlabelled branch"
        );
        Require(preview.Shots.Any(entry => entry.Node == shot.Node), "No conditional preview");
        Require(
            preview
                .Shots.Where(entry => entry.Node == shot.Node)
                .All(entry => cameraTracks[0].References.Contains(entry.Command.Id!.Value)),
            "Mixed condition branches"
        );

        for (int index = 0; index < timeline.Items.Length; index++)
            if (timeline.Items[index].Tag == "TMAL")
                timeline.Items[index] = timeline.Items[index] with { References = [] };
        var orphan = new CutsceneSequence(file);
        Require(orphan.Shots.All(entry => entry.Node != shot.Node), "Unreachable shot in preview");
        Require(
            orphan
                .Commands.Where(command => command.Node == shot.Node)
                .All(command => command.Status == CutsceneCommandKind.Unreachable),
            "Unreachable instruction"
        );
        Require(
            !orphan.Segments.Single(entry => entry.Node == shot.Node).ConditionalPreview,
            "Orphan branch"
        );
        Console.WriteLine(
            "CTTL isolation, shared commands, conditional preview and orphan cameras OK"
        );
    }

    private static void VerifyPlayback(CutsceneSequence sequence)
    {
        var actor = sequence.Participants.Single(participant => participant.Id == 4278190082u);
        var first = sequence.ActorAt(actor, 595).World.Translation;
        var middle = sequence.ActorAt(actor, 625).World.Translation;
        Require(
            Vector3.Distance(first, new Vector3(93.08285f, 22.66222f, 173.9558f)) < .001f,
            "Model curve placement"
        );
        Require(
            Vector3.Distance(first, middle) > .01f
                && first == sequence.ActorAt(actor, 595).World.Translation,
            "Model curve seek"
        );
        var origin = sequence.Tracks.StreamingOriginAt(9);
        Require(
            sequence.Tracks.StreamingOriginAt(0) == null
                && origin != null
                && Vector3.Distance(origin.Value, new Vector3(89.91737f, 35.632156f, 179.41602f))
                    < .001f,
            "Streaming origin interpolation"
        );
        var track = new CutsceneStreamingTrack(
            3,
            new TimelineCommand.StreamingOrigin(1, 0, [Vector3.Zero, Vector3.UnitX], 65535, 0, 2, 6)
        );
        Require(
            track.Sample(2) == null
                && track.Sample(4) == Vector3.UnitX * .5f
                && track.Sample(8) == Vector3.UnitX
                && track.Sample(9) == null,
            "Streaming interval"
        );
    }

    public static void VerifyWeaponVisibility(CutsceneSequence sequence)
    {
        var hidden = sequence.Cues.First(cue =>
            cue.Command.Instruction is TimelineCommand.WeaponVisibility
        );
        var owner = sequence.Participants.Single(participant =>
            participant.Id == hidden.Participant
        );
        Require(
            sequence.ActorAt(owner, hidden.Start - 1).WeaponVisible
                && !sequence.ActorAt(owner, hidden.Start).WeaponVisible,
            "Independent weapon visibility"
        );
    }

    private static void VerifyTangentFrame()
    {
        uint[] attributes = [1, 2, 3, 0xff000000, 0];
        var basis = new TangentFrame(Vector3.UnitX, Vector3.UnitZ);
        var rotation =
            Matrix4x4.CreateRotationY(MathF.PI / 2) * Matrix4x4.CreateTranslation(10, 20, 30);
        basis.Transform(rotation).Write(attributes, 0);
        var rotated = TangentFrame.Read(attributes, 0);
        Require(
            Vector3.Distance(rotated.Binormal, -Vector3.UnitZ) < .01f
                && Vector3.Distance(rotated.Tangent, Vector3.UnitX) < .01f
                && attributes[3] >> 24 == 255
                && attributes[4] >> 24 == 0,
            "Tangent rotation and handedness"
        );
    }

    private static void Require(bool condition, string message)
    {
        if (!condition)
            throw new InvalidDataException(message);
    }
}
