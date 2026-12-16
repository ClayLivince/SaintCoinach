#nullable enable
using System;
using System.Collections.Generic;
using SaintCoinach.Definitions;

namespace SaintCoinach.Xiv;

/// <summary>Relative values are percentage points. A null limit means uncapped.</summary>
public sealed record ConsumableBonus(BaseParamRow Parameter, int Value, bool IsRelative, int? Limit);

public sealed record ConsumableEffect(bool HighQuality, IReadOnlyList<ConsumableBonus> Bonuses,
    TimeSpan? Duration = null, int? Group = null, ItemFoodRow? Food = null);

public sealed partial class ItemRow
{
    public TimeSpan Cooldown => TimeSpan.FromSeconds(Cooldowns);

    public ConsumableEffect? GetEffect(bool highQuality = false) =>
        highQuality && !CanBeHq ? null : ItemAction?.GetEffect(highQuality);
}

public sealed partial class ItemFoodRow
{
    public IEnumerable<ConsumableBonus> GetBonuses(bool highQuality = false)
    {
        foreach (var bonus in BonusParams)
        {
            if (bonus.BaseParam is not { } parameter) continue;
            var maximum = highQuality ? bonus.MaxHQ : bonus.Max;
            yield return new(parameter, highQuality ? bonus.ValueHQ : bonus.Value,
                bonus.IsRelative, bonus.IsRelative && maximum != 0 ? maximum : null);
        }
    }
}

public sealed partial class ItemActionRow
{
    // HQ data is a complete value, unlike the additive bonuses on equipment.
    public ConsumableEffect? GetEffect(bool highQuality = false)
    {
        var game = Source.Sheet.Source.Game;
        var rules = game.Rules;
        if (ActionKind is not { } kind) return null;
        var data = Datas;
        int? Read(string map, string name)
        {
            if (rules.Id(map, name) is not int index || index >= data.Count) return null;
            var entry = data[index];
            return highQuality ? entry.HQ : entry.Data;
        }

        var tables = game.Tables.In(Source.Sheet.Language);
        if (rules.Lookup("actionTargets", kind) == "ItemFood")
        {
            if (Read("actionDataIndices", kind) is not int id || id == 0 ||
                !tables.ItemFood.TryGetRow(id, out var food)) return null;
            var duration = Read("enhancementIndices", "duration");
            return new(highQuality, new List<ConsumableBonus>(food.GetBonuses(highQuality)),
                duration.HasValue ? TimeSpan.FromSeconds(duration.Value) : null,
                Read("enhancementIndices", "group"), food);
        }

        if (rules.Lookup("recoveryParams", kind) is not { } resources) return null;
        var bonuses = new List<ConsumableBonus>();
        foreach (var resource in resources.Split('/'))
        {
            var key = kind + "." + resource;
            if (rules.Id("pointParams", resource) is not int param ||
                !tables.BaseParam.TryGetRow(param, out var parameter) ||
                Read("recoveryAmountIndices", key) is not int amount) return null;
            var limit = Read("recoveryLimitIndices", key);
            if (limit == null && rules.Lookup("recoveryLimitIndices", key) != null) return null;
            bonuses.Add(new(parameter, amount, limit > 0, limit > 0 ? limit : null));
        }
        return new(highQuality, bonuses);
    }
}
