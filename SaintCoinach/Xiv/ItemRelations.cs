#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;

namespace SaintCoinach.Xiv;

// One index per language on its owning game. Reading an Item alone never scans other tables.
internal sealed class ItemRelations(SheetCatalog tables)
{
    #region Fields

    internal readonly Lazy<(ILookup<int, ShopExchange> Rewards, ILookup<int, ShopExchange> Costs)> Shops =
        new(() =>
        {
            var exchanges = tables.GetShopExchanges().ToArray();
            return (Index(exchanges, e => e.Rewards), Index(exchanges, e => e.Costs));
        });

    #endregion

    private static ILookup<int, ShopExchange> Index(ShopExchange[] exchanges,
        Func<ShopExchange, IReadOnlyList<ShopAmount>> select) =>
        exchanges.SelectMany(e => select(e).Select(a => a.Item).OfType<Item>()
            .Select(i => i.RowId).Distinct().Select(id => (id, e))).ToLookup(v => v.id, v => v.e);

    internal readonly Lazy<ILookup<int, IItemSource>> Other = new(() =>
        Sources(tables).SelectMany(s => s.Items.Select(i => i.RowId).Distinct().Select(id => (id, s)))
            .ToLookup(v => v.id, v => v.s));

    private static IEnumerable<IItemSource> Sources(SheetCatalog t)
    {
        if (t.Supports<InstanceContent>()) foreach (var s in t.InstanceContent) yield return s;
        if (t.Supports<ContentRoulette>()) foreach (var s in t.ContentRoulette) yield return s;
        if (t.Supports<Achievement>()) foreach (var s in t.Achievement) yield return s;
        if (t.Supports<Quest>() && t.Supports<BeastRankBonus>()) foreach (var s in t.Quest) yield return s;
        if (t.Supports<Leve>() && t.Supports<LeveRewardItem>() && t.Supports<LeveRewardItemGroup>())
            foreach (var s in t.Leve) yield return s;
        if (t.Supports<GatheringPointBase>() && t.Supports<GatheringItem>() && t.Supports<SpearfishingItem>())
            foreach (var s in t.GatheringPointBase) yield return s;
        if (t.Supports<FishingSpot>()) foreach (var s in t.FishingSpot) yield return s;
        if (t.Supports<RetainerTask>() && t.Supports<RetainerTaskNormal>() && t.Supports<RetainerTaskRandom>()) foreach (var s in t.RetainerTask) yield return s;
        if (t.Supports<CompanyCraftSequence>()) foreach (var s in t.CompanyCraftSequence) yield return s;
    }
}
