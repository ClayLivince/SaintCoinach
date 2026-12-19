#nullable enable
using System;
using System.Collections.Generic;
using SaintCoinach.Definitions;

namespace SaintCoinach.Xiv;

public sealed partial class ItemAction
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

    public IEnumerable<DefinedValue> Targets(bool highQuality = false)
    {
        var game = Source.Sheet.Source.Game;
        var rules = game.Rules;
        if (ActionKind is not { } kind || rules.Lookup("actionTargets", kind) is not { } names ||
            rules.Id("actionDataIndices", kind) is not int index || index >= Datas.Count) yield break;
        var data = Datas[index];
        var key = highQuality ? data.HQ : data.Data;
        var language = Source.Sheet.Language;
        if (key == 0) yield break;
        foreach (var name in names.Split('/'))
        {
            if (!game.CanReadSheet(name, language)) continue;
            foreach (var row in game.GetSheet(name, language).LookupAll(key, rules.Lookup("actionTargetKeys", kind)))
                yield return row;
        }
    }

    public string? ActionKind => DefinedValue.Key(Source[nameof(Action)].Raw) is int action
        ? Source.Sheet.Source.Game.Rules.Lookup("actionKinds", action) : null;
    public int DataCount => Datas.Count;
    public ushort GetData(int index) => Datas[index].Data;
    public ushort GetHqData(int index) => Datas[index].HQ;

    public int Type => DefinedValue.Key(Source[nameof(Action)].Raw) ?? 0;
}
