#nullable enable
using System.Collections.Generic;
using SaintCoinach.Definitions;
using SaintCoinach.Ex;

namespace SaintCoinach.Xiv;

/// <summary>Resolved on the requested client. Retired currencies do not fill gaps in reward slots.</summary>
public sealed class TomestoneCurrencies
{
    private readonly DefinitionGame game;
    private readonly Language language;

    internal TomestoneCurrencies(DefinitionGame game, Language language) =>
        (this.game, this.language) = (game, language);

    public TomestonesItem? Poetics => ByRole("poetics");
    public TomestonesItem? Previous => ByRole("previous");
    public TomestonesItem? Current => ByRole("current");

    public TomestonesItem? ByRole(string role) =>
        game.Rules.Id("tomestoneSlots", role) is int slot ? BySlot(slot) : null;

    public TomestonesItem? BySlot(int slot)
    {
        if (slot <= 0 || !game.CanReadSheet("TomestonesItem", language)) return null;
        using var rows = game.GetSheet("TomestonesItem", language)
            .LookupAll(slot, nameof(TomestonesItem.Tomestones)).GetEnumerator();
        if (!rows.MoveNext()) return null;
        var match = rows.Current;
        return rows.MoveNext() ? null : new TomestonesItem(match);
    }

    internal IEnumerable<TomestoneReward> Rewards(int a, int b, int c)
    {
        foreach (var (column, amount) in new[] { ("A", a), ("B", b), ("C", c) })
        {
            if (amount == 0) continue;
            var role = game.Rules.Lookup("rewardTomestones", column);
            var slot = role == null ? null : game.Rules.Id("tomestoneSlots", role);
            var item = slot.HasValue && game.CanReadSheet("Item", language)
                ? BySlot(slot.Value)?.Item : null;
            yield return new(column, role, slot, item, amount);
        }
    }
}
