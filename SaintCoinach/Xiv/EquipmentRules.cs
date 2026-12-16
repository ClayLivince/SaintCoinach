#nullable enable
using System;
using System.Collections.Generic;
using SaintCoinach.Definitions;

namespace SaintCoinach.Xiv;

public sealed record EquipmentStat(BaseParamRow Parameter, double Normal, double HighQuality);

/// <summary>Estimated stat ceiling, not a guarantee of materia eligibility.</summary>
public sealed record MeldEstimate(int LevelValue, int SlotPermille, int ModifierPercent, int Maximum,
    double Present)
{
    public double Remaining => Math.Max(0, Maximum - Present);
}

public sealed partial class ItemRow
{
    /// <summary>Unconditional stats only. Conditional bonuses remain available on Parameters.</summary>
    public IReadOnlyDictionary<int, EquipmentStat> GetEquipmentStats()
    {
        var result = new Dictionary<int, EquipmentStat>();
        var canHq = CanBeHq;
        foreach (var value in Parameters)
        {
            var id = value.Parameter.RowId;
            if (value.Kind is not ("Base" or "Primary" or "Hq")) continue;
            var delta = value.Kind == "Hq";
            if (delta && !canHq) continue;
            result.TryGetValue(id, out var old);
            result[id] = new(value.Parameter, (old?.Normal ?? 0) + (delta ? 0 : value.Amount),
                (old?.HighQuality ?? 0) + value.Amount);
        }
        return result;
    }

    public MeldEstimate? EstimateMeld(int parameterId, bool highQuality = false)
    {
        if (highQuality && !CanBeHq) return null;
        var game = Source.Sheet.Source.Game;
        var rules = game.Rules;
        if (rules.Lookup("itemLevelFields", parameterId) is not { } levelField ||
            EquipSlotCategory is not { } slot || rules.Lookup("slotFactors", slot.RowId) is not { } factorField ||
            LevelItem is not { } level ||
            !game.Tables.In(Source.Sheet.Language).BaseParam.TryGetRow(parameterId, out var parameter)) return null;

        static int? Read(TypedRecord row, string name) =>
            row.Source.Sheet.Binding.Fields.ContainsKey(name) ? DefinedValue.Key(row.Source[name].Raw) : null;
        var role = BaseParamModifier;
        var modifiers = parameter.MeldParam;
        if (role >= modifiers.Count || Read(level, levelField) is not int basis ||
            Read(parameter, factorField) is not int factor) return null;
        int modifier = modifiers[role];
        var maximum = (int)Math.Round((decimal)basis * factor * modifier / 100000m, MidpointRounding.AwayFromZero);
        var stat = GetEquipmentStats().GetValueOrDefault(parameterId);
        return new(basis, factor, modifier, maximum, (highQuality ? stat?.HighQuality : stat?.Normal) ?? 0);
    }
}
