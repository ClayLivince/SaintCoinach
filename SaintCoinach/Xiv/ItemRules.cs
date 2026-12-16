#nullable enable
using System.Collections.Generic;
using SaintCoinach.Definitions;

namespace SaintCoinach.Xiv;

public sealed record ItemParameter(BaseParamRow Parameter, double Amount, string? Kind, int? Index);

public sealed partial class ItemRow
{
    public bool IsDyeable => DyeCount > 0;
    public bool IsAetherialReducible => AetherialReduce > 0;
    public bool IsMaterializable => MaterializeType > 0;
    public uint ExpertDeliverySeals => Rarity > 1 && PriceLow > 0 && LevelItem is { } level &&
        Source.Sheet.Source.Game.Tables.In(Source.Sheet.Language).GCSupplyDutyReward.TryGetRow(level.RowId, out var reward)
        ? reward.SealsExpertDelivery : 0;

    public IEnumerable<ItemParameter> Parameters
    {
        get
        {
            var game = Source.Sheet.Source.Game;
            var sheet = game.Tables.In(Source.Sheet.Language).BaseParam;
            foreach (var (columnName, amount) in new (string, double)[] {
                (nameof(DamagePhys), DamagePhys), (nameof(DamageMag), DamageMag), (nameof(Delayms), Delayms / 1000d),
                (nameof(BlockRate), BlockRate), (nameof(Block), Block),
                (nameof(DefensePhys), DefensePhys), (nameof(DefenseMag), DefenseMag) })
                if (amount != 0 && game.Rules.Id("primaryParams", columnName) is int id && sheet.TryGetRow(id, out var primary))
                    yield return new(primary, amount, "Primary", null);

            var normal = BaseParams;
            for (var i = 0; i < normal.Count; i++)
                if (normal[i].BaseParam is { } parameter)
                    yield return new(parameter, normal[i].Value, "Base", i);

            var bonus = BaseParams2;
            var kind = DefinedValue.Key(Source[nameof(ItemSpecialBonus)].Raw) is int key
                ? game.Rules.Lookup("bonusKinds", key) : null;
            for (var i = 0; i < bonus.Count; i++)
                if (bonus[i].Special is { } special)
                    yield return new(special, bonus[i].ValueSpecial, kind, i);
        }
    }

    public string? ItemKind => Source.Sheet.Source.Game.Rules.Lookup("itemKinds", ItemUICategory?.RowId ?? 0);
    public int? ModelCharacterType => DefinedValue.Key(Source[nameof(EquipRestriction)].Raw) is int restriction
        ? Source.Sheet.Source.Game.Rules.Id("equipModels", restriction) : null;
}

public sealed partial class ItemActionRow
{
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
            if (!game.CheckSheet(name, language).Compatible) continue;
            foreach (var row in game.GetSheet(name, language).LookupAll(key, rules.Lookup("actionTargetKeys", kind)))
                yield return row;
        }
    }

    public string? ActionKind => DefinedValue.Key(Source[nameof(Action)].Raw) is int action
        ? Source.Sheet.Source.Game.Rules.Lookup("actionKinds", action) : null;
}

public sealed partial class TribeRow
{
    public int? MaleModelTypeKey => Source.Sheet.Source.Game.Rules.Id("tribeMale", RowId);
    public int? FemaleModelTypeKey => Source.Sheet.Source.Game.Rules.Id("tribeFemale", RowId);
}

public sealed partial class QuestRow
{
    public string? ExpansionCode => Expansion is { } expansion
        ? Source.Sheet.Source.Game.Rules.Lookup("expansionCodes", expansion.RowId) : null;
}
