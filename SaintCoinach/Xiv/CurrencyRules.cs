#nullable enable
using System.Collections.Generic;
using SaintCoinach.Definitions;
using SaintCoinach.Ex;

namespace SaintCoinach.Xiv;

public sealed record TomestoneReward(string Column, string? Role, int? Slot, ItemRow? Item, int Amount);

/// <summary>Resolved on the requested client. Retired currencies do not fill gaps in reward slots.</summary>
public sealed class TomestoneCurrencies
{
    private readonly DefinitionGame game;
    private readonly Language language;

    internal TomestoneCurrencies(DefinitionGame game, Language language) =>
        (this.game, this.language) = (game, language);

    public TomestonesItemRow? Poetics => ByRole("poetics");
    public TomestonesItemRow? Previous => ByRole("previous");
    public TomestonesItemRow? Current => ByRole("current");

    public TomestonesItemRow? ByRole(string role) =>
        game.Rules.Id("tomestoneSlots", role) is int slot ? BySlot(slot) : null;

    public TomestonesItemRow? BySlot(int slot)
    {
        if (slot <= 0 || !game.CheckSheet("TomestonesItem", language).Compatible) return null;
        using var rows = game.GetSheet("TomestonesItem", language)
            .LookupAll(slot, nameof(TomestonesItemRow.Tomestones)).GetEnumerator();
        if (!rows.MoveNext()) return null;
        var match = rows.Current;
        return rows.MoveNext() ? null : new TomestonesItemRow(match);
    }

    internal IEnumerable<TomestoneReward> Rewards(int a, int b, int c)
    {
        foreach (var (column, amount) in new[] { ("A", a), ("B", b), ("C", c) })
        {
            if (amount == 0) continue;
            var role = game.Rules.Lookup("rewardTomestones", column);
            var slot = role == null ? null : game.Rules.Id("tomestoneSlots", role);
            var item = slot.HasValue && game.CheckSheet("Item", language).Compatible
                ? BySlot(slot.Value)?.Item : null;
            yield return new(column, role, slot, item, amount);
        }
    }
}

public sealed partial class SheetCatalog
{
    public TomestoneCurrencies GetTomestones() => new(game, language ?? game.DefaultLanguage);
}

public sealed partial class ContentRouletteRow
{
    public IEnumerable<TomestoneReward> TomestoneRewards =>
        Source.Sheet.Source.Game.Tables.In(Source.Sheet.Language).GetTomestones()
            .Rewards(RewardTomeA, RewardTomeB, RewardTomeC);
}

public sealed partial class InstanceContentRow
{
    public IEnumerable<TomestoneReward> TomestoneRewards
    {
        get
        {
            int a = FinalBossCurrencyA, b = FinalBossCurrencyB, c = FinalBossCurrencyC;
            foreach (var boss in Boss)
            {
                a += boss.CurrencyA;
                b += boss.CurrencyB;
                c += boss.CurrencyC;
            }
            return Source.Sheet.Source.Game.Tables.In(Source.Sheet.Language).GetTomestones().Rewards(a, b, c);
        }
    }
}
