#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using SaintCoinach.Inspection;

namespace SaintCoinach.Graphics.Cutscene;

using SaintCoinach.Graphics.Effect;
using Vector3 = System.Numerics.Vector3;

public sealed class CutsceneEffects
{
    #region Fields

    readonly CutsceneSequence sequence;
    readonly Dictionary<uint, Preview.Motion> motions = [];
    readonly List<(CutsceneEffect Cue, Effect Fx, CutsceneParticipant Actor)> effects = [];

    #endregion

    public void BindActor(uint id, Preview.Motion motion) => motions.TryAdd(id, motion);

    public CutsceneEffects(
        IO.PackCollection packs,
        CutsceneSequence sequence,
        CancellationToken token,
        Action<string> log
    )
    {
        this.sequence = sequence;
        Dictionary<string, byte[]> cache = new();
        foreach (var cue in sequence.Tracks.Effects)
        {
            token.ThrowIfCancellationRequested();
            if (
                sequence.Participants.FirstOrDefault(participant =>
                    participant.Id == cue.Participant
                )
                is not { } actor
            )
            {
                log($"Missing effect anchor #{cue.Participant}");
                continue;
            }
            try
            {
                if (!cache.TryGetValue(cue.Path, out var bytes))
                    cache[cue.Path] = bytes = packs.GetFile(cue.Path).GetData();
                effects.Add((cue, new Effect(packs, bytes, token), actor));
            }
            catch (Exception e) when (e is not (OperationCanceledException or OutOfMemoryException))
            {
                log(cue.Path + "   " + e.Message);
            }
        }
    }

    public IEnumerable<(Effect Fx, float Time, EffectPlacement Placement, EffectPose Pose)> At(
        float frame
    )
    {
        foreach (var (cue, fx, actor) in effects)
        {
            float age = (frame - cue.Start) / CutsceneSequence.FramesPerSecond;
            if (age < 0 || frame >= cue.End || age >= fx.Duration)
                continue;
            var state = sequence.ActorAt(actor, frame);
            if (state.Opacity <= 0)
                continue;
            var color = cue.Tint(frame);
            color.W *= state.Opacity;
            var placement = new EffectPlacement(
                Vector3.One,
                Vector3.Zero,
                Vector3.Zero,
                color,
                default,
                default
            );
            var pose = motions.TryGetValue(actor.Id, out var motion)
                ? motion.CaptureScenePose(state.World)
                : new EffectPose(new Dictionary<string, int>(), [], 1, 0)
                {
                    WeaponRoot = state.World,
                };
            yield return (fx, age, placement, pose);
        }
    }
}
