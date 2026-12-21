#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using SaintCoinach.Inspection;

namespace SaintCoinach.Graphics.Preview;

using SaintCoinach.Graphics.Cutscene;
using Vector3 = System.Numerics.Vector3;

public sealed partial class Motion
{
    #region Fields

    readonly List<(CutsceneMotion Cue, Clip? Clip)> expressions = [];
    readonly List<(CutsceneMotion Cue, Clip? Clip)> lipSync = [];
    readonly Dictionary<uint, (int Bone, Vector3 Offset)> cameraAnchors = [];
    Matrix4x4[]? cameraPose;
    float cameraFrame = float.NaN;
    int[] faceMap = [];
    float faceTime;
    Clip? intro;
    readonly List<(CutsceneMotion Cue, Clip Clip)> bodyCues = [];
    readonly List<(CutsceneMotion Cue, Clip Clip)> gestureCues = [];
    readonly List<(CutsceneMotion Cue, Clip? Clip)> blinks = [];
    readonly Dictionary<CutsceneClip, Clip> boundClips = [];

    #endregion

    #region Properties

    public int CutsceneStart { get; internal set; }
    public int BodyCueCount => bodyCues.Count;
    public int GestureCount => gestureCues.Count;
    public int BlinkCount => blinks.Count(item => item.Clip != null);
    public int LipSyncCount => lipSync.Count(entry => entry.Clip != null);
    public int ExpressionCount => expressions.Count(x => x.Clip != null);
    internal bool LoopCutsceneIdle { get; set; }

    #endregion

    // C004 references actor-relative EID points, including moving hips and spine.
    void ReadCameraAnchors(IO.PackCollection packs, string skeleton)
    {
        var path = Path.ChangeExtension(skeleton.Replace("/skl_", "/eid_"), "eid");
        if (!packs.TryGetFile(path, out var file))
            return;
        try
        {
            foreach (var point in EidFile.Read(file.GetData()).Points)
                if (boneIndices.TryGetValue(point.Bone, out int index))
                    cameraAnchors.TryAdd((uint)point.Id, (index, point.Position));
        }
        catch (InvalidDataException)
        {
            // An optional attachment file must not invalidate the body animation.
        }
    }

    // A held shot must use the bones at its own start, even after a seek. Evaluate
    // only the skeleton here, leaving the current skinned vertices untouched.
    public Vector3? CameraAnchor(uint id, float frame)
    {
        if (!cameraAnchors.TryGetValue(id, out var point))
            return null;
        cameraPose ??= new Matrix4x4[parents.Length];
        if (cameraFrame != frame)
        {
            rest.CopyTo(cameraPose, 0);
            if (bodyCues.Count != 0 || gestureCues.Count != 0)
                SampleCutsceneBody(frame, cameraPose);
            else if (first.Sampler.Duration > 0)
                SampleBody(
                    first,
                    (frame / CutsceneSequence.FramesPerSecond) % first.Sampler.Duration,
                    cameraPose
                );
            for (int i = 0; i < parents.Length; i++)
                if (parents[i] >= 0)
                    cameraPose[i] *= cameraPose[parents[i]];
            cameraFrame = frame;
        }
        return Vector3.Transform(point.Offset, cameraPose[point.Bone]) * height;
    }

    internal void BindIntro(byte[] data, int index) => intro = bindNext(data, index);

    internal bool NeedsIntro => bodyCues.Count == 0 || bodyCues[0].Cue.Start > 0;

    internal void BindBodyCue(CutsceneMotion cue, CutsceneClip source, byte[] data, bool initial)
    {
        if (!boundClips.TryGetValue(source, out var clip))
            boundClips[source] = clip = initial ? first : bindNext(data, source.Clip.Index);
        var track = clip.Additive ? gestureCues : bodyCues;
        track.Add((cue, clip));
        if (bodyCues.Count == 1)
            CutsceneStart = bodyCues[0].Cue.Start;
    }

    // A directed C010 may play a trimmed or retimed span. C040/C090 can keep a
    // resident pose running indefinitely. Derive both clocks from the seek position.
    static float ClipSeconds(CutsceneMotion cue, Clip clip, float frame)
    {
        const float rate = CutsceneSequence.FramesPerSecond;
        float elapsed = Math.Max(0, frame - cue.Start);
        float seconds = (cue.FirstFrame + elapsed) / rate;
        if (
            cue.LastFrame is float end
            && cue.Duration is > 0
            && MotionTiming.Create(cue.Duration.Value, cue.FirstFrame, end) is { } timing
        )
            seconds = timing.Sample(elapsed / rate, rate);
        bool cycle =
            cue.Duration == null
            || cue.Name.EndsWith("_loop", StringComparison.OrdinalIgnoreCase)
            || cue.Name.EndsWith("_id0", StringComparison.OrdinalIgnoreCase)
            || (
                cue.Name.StartsWith("cbfm_move_", StringComparison.Ordinal)
                && !cue.Name.EndsWith("_start", StringComparison.Ordinal)
                && !cue.Name.EndsWith("_end", StringComparison.Ordinal)
            );
        if (cycle && clip.Sampler.Duration > 0 && seconds >= clip.Sampler.Duration)
            seconds %= clip.Sampler.Duration;
        return Math.Clamp(seconds, 0, clip.Sampler.Duration);
    }

    (int Index, float Time) SampleCutsceneBody(float frame, Matrix4x4[] destination)
    {
        int index = bodyCues.FindLastIndex(item => item.Cue.Start <= frame);
        float time = 0;
        if (index >= 0)
        {
            var (cue, clip) = bodyCues[index];
            time = ClipSeconds(cue, clip, frame);
            SampleBody(clip, time, destination);
        }
        else if (intro != null && intro.Sampler.Duration > 0)
            SampleBody(
                intro,
                (frame / CutsceneSequence.FramesPerSecond) % intro.Sampler.Duration,
                destination
            );
        // An additive PAP supplies local deltas, not a replacement skeleton.
        foreach (var (cue, clip) in gestureCues)
        {
            if (cue.Start > frame)
                break;
            if (
                frame - cue.Start
                >= (cue.Duration ?? clip.Sampler.Duration * CutsceneSequence.FramesPerSecond)
            )
                continue;
            clip.Sampler.Sample(
                ClipSeconds(cue, clip, frame),
                (track, translation, rotation, scale) =>
                {
                    int bone = clip.Map[track];
                    if (bone >= 0)
                        destination[bone] =
                            Compose(translation, rotation, scale) * destination[bone];
                }
            );
        }
        return (Math.Max(0, index), time);
    }

    public void SampleCutscene(float frame)
    {
        faceTime = frame;
        float time = (frame - CutsceneStart) / CutsceneSequence.FramesPerSecond;
        if (LoopCutsceneIdle && first.Sampler.Duration > 0)
            time %= first.Sampler.Duration;
        Sample(time, -1, frame < CutsceneStart);
    }

    static (string[] Names, int[] Parents, Matrix4x4[] BindPose, Matrix4x4[] World) WithFace(
        IO.PackCollection packs,
        (string[] Names, int[] Parents, Matrix4x4[] BindPose, Matrix4x4[] World) body,
        string path,
        out int[] faceMap
    )
    {
        // The face's root (j_kao) belongs to the body. Never replace its animated transform.
        var face = ReadRig(packs, path);
        var names = body.Names.ToList();
        var parent = body.Parents.ToList();
        var bind = body.BindPose.ToList();
        var worldPose = body.World.ToList();
        var indices = new int[face.Names.Length];
        faceMap = Enumerable.Repeat(-1, indices.Length).ToArray();
        for (int i = 0; i < indices.Length; i++)
        {
            int existing = names.IndexOf(face.Names[i]);
            if (existing >= 0)
            {
                indices[i] = existing;
                continue;
            }
            int ancestor = face.Parents[i] < 0 ? -1 : indices[face.Parents[i]];
            if (ancestor < 0)
            {
                indices[i] = -1;
                continue;
            }
            indices[i] = faceMap[i] = names.Count;
            names.Add(face.Names[i]);
            parent.Add(ancestor);
            bind.Add(face.BindPose[i]);
            worldPose.Add(face.BindPose[i] * worldPose[ancestor]);
        }
        return (names.ToArray(), parent.ToArray(), bind.ToArray(), worldPose.ToArray());
    }

    internal void AddExpression(IO.PackCollection packs, CutsceneMotion cue, CutsceneClip? clip)
    {
        var track =
            cue.IsBlink ? blinks
            : cue.IsLipSync ? lipSync
            : expressions;
        if (clip == null)
        {
            track.Add((cue, null));
            return;
        }
        if (boundClips.TryGetValue(clip, out var cached))
        {
            track.Add((cue, cached));
            return;
        }
        var bound = Bind(packs, packs.GetFile(clip.Path).GetData(), clip.Clip.Index, "", [], null);
        var map = bound.Map.Select(i => (uint)i < faceMap.Length ? faceMap[i] : -1).ToArray();
        if (!map.Any(i => i >= 0))
            throw new InvalidDataException("No matching facial bones");
        boundClips[clip] = bound with { Map = map };
        track.Add((cue, boundClips[clip]));
    }

    void SampleExpression()
    {
        ApplyFaceTrack(expressions);
        ApplyFaceTrack(lipSync);
        ApplyFaceTrack(blinks);
    }

    private void ApplyFaceTrack(List<(CutsceneMotion Cue, Clip? Clip)> track)
    {
        if (track.Count == 0)
            return;
        var (cue, clip) = track.LastOrDefault(entry => entry.Cue.Start <= faceTime);
        if (clip == null)
            return;
        float elapsed = faceTime - cue.Start;
        if (
            (cue.IsLipSync || cue.IsBlink)
            && elapsed >= (cue.Duration ?? clip.Sampler.Duration * CutsceneSequence.FramesPerSecond)
        )
            return;
        clip.Sampler.Sample(
            ClipSeconds(cue, clip, faceTime),
            (index, t, q, s) =>
            {
                int bone = clip.Map[index];
                if (bone < 0)
                    return;
                var transform = Compose(t, q, s);
                local[bone] = clip.Additive
                    ? transform * (cue.IsLipSync || cue.IsBlink ? local[bone] : rest[bone])
                    : transform;
            }
        );
    }
}
