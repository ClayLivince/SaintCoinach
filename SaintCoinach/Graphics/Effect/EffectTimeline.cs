#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using SaintCoinach.Inspection;

namespace SaintCoinach.Graphics.Effect;

using SaintCoinach.Graphics.Preview;

// TMB cue frames run at the selected rate. AVFX and reaction durations use 30 Hz.
public sealed class EffectTimeline
{
    #region Fields

    readonly float fps,
        offset,
        preroll,
        effectsEnd;
    readonly int[] impacts;

    #endregion
    #region Properties

    public IReadOnlyList<int> Impacts => impacts;
    public EffectPlacement? Placement { get; }
    public (Effect Fx, float Delay, EffectPlacement? Placement)[] Layers { get; }

    #endregion

    public EffectTimeline((Effect Fx, TimelineClip Event)[] loaded, int startFrame, float fps)
    {
        if (!float.IsFinite(fps) || fps <= 0)
            throw new ArgumentOutOfRangeException(nameof(fps));
        this.fps = fps;
        offset = loaded.Length == 0 ? 0 : (loaded[0].Event.Frame - startFrame) / fps;
        // The primary layer keeps its identity even when an overlay starts first.
        preroll =
            loaded.Length == 0
                ? 0
                : Math.Max(0, (startFrame - loaded.Min(x => x.Event.Frame)) / fps);
        impacts = ImpactFrames(loaded, startFrame);
        Placement = loaded.FirstOrDefault().Event?.Placement;
        var layers = new List<(Effect, float, EffectPlacement?)>();
        for (int i = 0; i < loaded.Length; i++)
        {
            var (fx, eventData) = loaded[i];
            float start = (eventData.Frame - startFrame) / fps - offset;
            if (i > 0)
                layers.Add((fx, start * fps / 30, eventData.Placement));
            // Repeat short cast loops until the release cue.
            if (eventData.CastFrames > 0 && fx.Duration >= .25f)
                for (
                    int j = 1;
                    j <= 32 && (eventData.Frame + j * fx.Duration * 30) < eventData.CastFrames;
                    j++
                )
                    layers.Add((fx, start * fps / 30 + j * fx.Duration, eventData.Placement));
        }
        Layers = layers.ToArray();
        // Keep the final PAP pose until the last event and its particle tail have finished.
        effectsEnd = loaded
            .Select(x =>
                (x.Event.Frame - startFrame) / fps
                + Math.Max(x.Event.Frames, x.Fx.Duration * 30) / fps
            )
            .DefaultIfEmpty()
            .Max();
        foreach (var (fx, delay, _) in layers)
            effectsEnd = Math.Max(effectsEnd, offset + (delay + fx.Duration) * 30 / fps);
    }

    private static int[] ImpactFrames((Effect Fx, TimelineClip Event)[] loaded, int origin)
    {
        var explicitHits = new SortedSet<int>();
        var inferredHits = new SortedSet<int>();
        foreach (var (fx, cue) in loaded)
        {
            if (cue.Friendly || cue.Self || cue.Stage == "Cast")
                continue;
            if (cue.Stage == "Hit")
                explicitHits.Add(cue.Frame - origin);
            else if (!fx.PreviewUnscheduled && fx.FirstTargetFrame(cue.Placement) is int delay)
                inferredHits.Add(cue.Frame - origin + delay);
        }
        // A projectile is weaker evidence than an authored Hit or an actual
        // target emitter. Never schedule a second reaction for its trail.
        if (explicitHits.Count == 0 && inferredHits.Count == 0)
            foreach (var (fx, cue) in loaded)
                if (
                    !fx.PreviewUnscheduled
                    && !cue.Friendly
                    && !cue.Self
                    && cue.Stage == "Action"
                    && fx.ProjectileArrival(cue.Placement) is int arrival
                )
                    inferredHits.Add(cue.Frame - origin + arrival);

        // Nearby layers frequently describe one contact. Preserve distinct
        // authored hits, including fast multi-hit attacks.
        const int overlap = 3;
        foreach (int frame in inferredHits)
            if (explicitHits.GetViewBetween(frame - overlap, frame + overlap).Count == 0)
                explicitHits.Add(frame);
        return explicitHits.ToArray();
    }

    public static float Length(float motionEnd, float effectEnd, float leadIn) =>
        Math.Max(motionEnd, effectEnd) + leadIn;

    public float EndTime(float motionEnd, float reactionDuration, bool showTarget)
    {
        float tail =
            showTarget && impacts.Length != 0 ? (impacts[^1] + reactionDuration * 30) / fps : 0;
        return Length(motionEnd, Math.Max(effectsEnd, tail), preroll);
    }

    public float LocalFrame(float seconds) => (seconds - preroll) * fps;

    public float EffectTime(float seconds) => (seconds - offset - preroll) * fps / 30;

    public float MotionTime(float seconds, float duration) =>
        Math.Clamp(seconds - preroll, 0, duration);

    public float Visibility(float seconds, int origin, VisibilityCue[] cues)
    {
        float frame = (seconds - preroll) * fps + origin;
        float value = 1;
        foreach (var cue in cues)
            if (frame >= cue.Frame && frame < cue.Frame + cue.Frames)
                value = cue.Sample(frame);
        return value;
    }

    public void SampleTarget(Motion target, float seconds)
    {
        float frame = (seconds - preroll) * fps;
        int hit = Array.FindLastIndex(impacts, f => f <= frame);
        target.Sample(
            (seconds * fps / 30) % target.Duration,
            hit < 0 ? -1 : (frame - impacts[hit]) / 30
        );
    }
}
