#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;

namespace SaintCoinach.Inspection;

internal static class CutsceneSchedule
{
    // Only schedule the selected path. Fork targets start together and a join
    // waits for the last reachable input. Other alternatives are not extra scenes.
    internal static Dictionary<int, int>? Build(
        CutbFile cut,
        List<CutsceneSegment> segments,
        int? selectedNode
    )
    {
        // Keep indices stable when one CTTL is corrupt. It cannot contribute
        // duration or cues, but independent branches remain playable.
        if (segments.Count != cut.Nodes.Count(node => node.Tag == "CTTL"))
        {
            var valid = segments.ToDictionary(segment => segment.Node);
            segments = cut
                .Nodes.Index()
                .Where(item => item.Item.Tag == "CTTL")
                .Select(item =>
                    valid.GetValueOrDefault(item.Index)
                    ?? new CutsceneSegment(item.Index, 0, 0, false)
                )
                .ToList();
        }
        var links = cut
            .Nodes.Select(node => node.Content)
            .OfType<CutsceneContent.Links>()
            .FirstOrDefault()
            ?.Items;
        if (
            links is not { Length: > 1 }
            || links[0].Kind != CutsceneLinkKind.Entry
            || segments.Count != cut.Nodes.Count(node => node.Tag == "CTTL")
        )
            return null;
        var incoming = new List<int>[links.Length];
        for (int index = 0; index < links.Length; index++)
            incoming[index] = [];
        for (int index = 0; index < links.Length; index++)
        {
            var link = links[index];
            if (
                !Enum.IsDefined(link.Kind)
                || (link.Kind != CutsceneLinkKind.Join && (uint)link.Timeline >= segments.Count)
            )
                return null;
            foreach (var route in link.Routes)
            foreach (int target in route.Targets)
            {
                if ((uint)target >= links.Length)
                    return null;
                incoming[target].Add(index);
            }
        }

        // A manually selected TMTR predicate may belong to an alternate path.
        var ancestors = new HashSet<int>();
        var pending = new Queue<int>();
        if (selectedNode != null)
        {
            for (int index = 0; index < links.Length; index++)
                if (
                    links[index].Kind != CutsceneLinkKind.Join
                    && segments[links[index].Timeline].Node == selectedNode
                )
                    pending.Enqueue(index);
            while (pending.TryDequeue(out int current))
                if (ancestors.Add(current))
                    foreach (int predecessor in incoming[current])
                        pending.Enqueue(predecessor);
        }
        var targets = new int[links.Length][];
        int[] remaining = new int[links.Length];
        pending.Enqueue(0);
        int reached = 0;
        while (pending.TryDequeue(out int index))
        {
            if (targets[index] != null)
                continue;
            reached++;
            var routes = links[index].Routes;
            // No quest state in the viewer. Prefer the default arm and retain
            // unresolved predicate words for inspection.
            var route =
                routes.FirstOrDefault(option => option.Targets.Any(ancestors.Contains))
                ?? routes.FirstOrDefault(option => option.Predicate.Length == 0)
                ?? routes.LastOrDefault();
            targets[index] = route?.Targets ?? [];
            foreach (int target in targets[index])
            {
                remaining[target]++;
                pending.Enqueue(target);
            }
        }

        var starts = new int[links.Length];
        var schedule = new Dictionary<int, int>();
        bool exited = false;
        pending.Enqueue(0);
        while (pending.TryDequeue(out int index))
        {
            if (remaining[index] != 0)
                return null;
            reached--;
            var link = links[index];
            int end = starts[index];
            if (link.Kind != CutsceneLinkKind.Join)
            {
                var segment = segments[link.Timeline];
                if (!schedule.TryAdd(segment.Node, end))
                    return null;
                end = checked(end + segment.Duration);
            }
            if (link.Kind == CutsceneLinkKind.Exit)
                exited = true;
            foreach (int target in targets[index])
            {
                starts[target] = Math.Max(starts[target], end);
                if (--remaining[target] == 0)
                    pending.Enqueue(target);
            }
        }
        // Cycles or incomplete graphs retain the flat inspection order.
        return reached == 0 && exited ? schedule : null;
    }
}
