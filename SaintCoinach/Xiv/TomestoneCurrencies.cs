#nullable enable
using System.Collections.Generic;
using SaintCoinach.Ex;

namespace SaintCoinach.Xiv;

/// <summary>Resolved on the requested client. Retired currencies do not fill gaps in reward slots.</summary>
public sealed class TomestoneCurrencies
{
    private readonly ExCollection data;
    internal TomestoneCurrencies(ExCollection data) => this.data = data;

    #region Properties

    public TomestonesItem? Poetics => ByRole("poetics");
    public TomestonesItem? Previous => ByRole("previous");
    public TomestonesItem? Current => ByRole("current");

    #endregion

    public TomestonesItem? ByRole(string role) =>
        data.Rules.Id("tomestoneSlots", role) is int slot ? BySlot(slot) : null;

    public TomestonesItem? BySlot(int slot)
    {
        if (slot <= 0 || !data.CanReadSheet<TomestonesItem>()) return null;
        using var rows = data.GetSheet<TomestonesItem>()
            .LookupAll(slot, nameof(TomestonesItem.Tomestones)).GetEnumerator();
        if (!rows.MoveNext()) return null;
        var match = rows.Current;
        return rows.MoveNext() ? null : match;
    }

    internal IEnumerable<TomestoneReward> Rewards(int a, int b, int c)
    {
        foreach (var (column, amount) in new[] { ("A", a), ("B", b), ("C", c) })
        {
            if (amount == 0) continue;
            var role = data.Rules.Lookup("rewardTomestones", column);
            var slot = role == null ? null : data.Rules.Id("tomestoneSlots", role);
            var item = slot.HasValue && data.CanReadSheet<Item>()
                ? BySlot(slot.Value)?.Item : null;
            yield return new(column, role, slot, item, amount);
        }
    }
}
