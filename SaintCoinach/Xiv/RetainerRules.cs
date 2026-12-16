#nullable enable
using System;
using System.Collections.Generic;

namespace SaintCoinach.Xiv;

public enum VentureStat { ItemLevel, Gathering, Perception }
public sealed record VentureTier(int Index, byte? Quantity, VentureStat? Stat, int? Minimum);

public sealed partial class RetainerTaskRow
{
    public TimeSpan BaseDuration => TimeSpan.FromMinutes(MaxTimemin);
    public RetainerTaskNormalRow? Normal =>
        !IsRandom && Task.Link is { Sheet.Name: "RetainerTaskNormal" } task ? new(task) : null;
    public RetainerTaskRandomRow? Random =>
        IsRandom && Task.Link is { Sheet.Name: "RetainerTaskRandom" } task ? new(task) : null;

    public IEnumerable<VentureTier> Tiers
    {
        get
        {
            if (ClassJobCategory is not { } jobs) yield break;
            var kind = Source.Sheet.Source.Game.Rules.Lookup("ventureCategories", jobs.RowId);
            var normal = Normal;
            if (normal == null && Random == null) yield break;
            var quantities = normal?.Quantity;
            var parameters = normal == null ? null : RetainerTaskParameter?.Ventures;

            // Random ventures have an entry requirement but no guaranteed quantity.
            for (int i = 0; i < (quantities?.Count ?? 1); i++)
            {
                var threshold = i > 0 && parameters != null && i <= parameters.Count ? parameters[i - 1] : null;
                byte? quantity = quantities?[i];
                yield return kind switch
                {
                    "combat" => new(i, quantity, VentureStat.ItemLevel, i == 0 ? RequiredItemLevel : threshold?.ItemLevelDoW),
                    "land" or "fishing" when i == 0 => new(i, quantity, VentureStat.Gathering, RequiredGathering),
                    "land" => new(i, quantity, VentureStat.Perception, threshold?.PerceptionDoL),
                    "fishing" => new(i, quantity, VentureStat.Perception, threshold?.PerceptionFSH),
                    _ => new(i, quantity, null, null)
                };
            }
        }
    }
}
