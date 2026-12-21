#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using SaintCoinach.Inspection;

namespace SaintCoinach.Graphics.Preview;

public sealed record MotionEvents(TimelineClip[] Effects, CutsceneSound[] Sounds)
{
    public static MotionEvents Read(
        IO.PackCollection packs,
        byte[] pap,
        int index,
        int origin,
        string? timeline,
        IEnumerable<TimelineClip>? external,
        Action<string>? log = null
    )
    {
        var effects = external?.ToList() ?? [];
        var sounds = new List<CutsceneSound>();
        void Collect(IEnumerable<TimelineEvent> events, int shift, bool embedded)
        {
            foreach (var e in events)
            {
                if (
                    e.Type == TimelineReferenceKind.Sound
                    && e.SoundIndex >= 0
                    && e.Value.EndsWith(".scd", StringComparison.OrdinalIgnoreCase)
                )
                    sounds.Add(new(e.Frame + shift, e.Value, e.SoundIndex));
                if (
                    embedded
                    && e.Type == TimelineReferenceKind.Effect
                    && e.Value.EndsWith(".avfx", StringComparison.OrdinalIgnoreCase)
                )
                    effects.Add(
                        new(
                            e.Value,
                            Label: "PAP",
                            Frame: origin + e.Frame,
                            Placement: e.Placement,
                            Frames: e.Duration
                        )
                    );
            }
        }
        try
        {
            var block = AssetInspector.PapTimelines(pap).FirstOrDefault(t => t.Clip.Index == index);
            if (block != null && block.Data.Length <= 4 << 20)
                Collect(AssetInspector.TimelineEvents(block.Data.ToArray()), 0, true);
            if (timeline != null && AssetInspector.ReadActionTimeline(packs, timeline) is { } tmb)
                Collect(tmb.Events, -origin, false);
        }
        catch (Exception e) when (e is not (OperationCanceledException or OutOfMemoryException))
        {
            log?.Invoke(e.Message);
        }
        return new(
            effects
                .DistinctBy(clip => (clip.Path, clip.Frame, clip.Placement, clip.Frames))
                .OrderBy(clip => clip.Frame)
                .ToArray(),
            sounds.Distinct().OrderBy(s => s.Start).ToArray()
        );
    }
}
