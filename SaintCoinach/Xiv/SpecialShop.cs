#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using SaintCoinach.Ex;

namespace SaintCoinach.Xiv;

public sealed partial class SpecialShop : IShop
{
    #region Properties

    private SheetCatalog ShopTables => GameData.Tables;
    public IEnumerable<ENpcBase> Vendors => ShopTables.ShopNpcs(RowId);

    public IEnumerable<ShopOffer> Offers
    {
        get
        {
            var items = GameData.Tables.Item;
            var tomestones = GameData.Tables.GetTomestones();
            var listings = Listing;
            for (int index = 0; index < listings.Count; index++)
            {
                var listing = listings[index];
                var rewards = listing.Receives.Where(r => r.ReceiveCount > 0 &&
                    r.ItemId is > 0).ToArray();
                if (rewards.Length == 0) continue;
                var costs = new List<ShopCost>();
                foreach (var cost in listing.Costs)
                {
                    if (cost.CurrencyCost == 0 || cost.ItemId == 0)
                        continue;
                    // Interpret each cost independently. Never confuse a new currency key with an Item ID.
                    int key = cost.ItemId;
                    int? id = GameData.Rules.Lookup("shopCostKinds", cost.CostType) switch
                    {
                        "item" => key,
                        "tomestone" => tomestones.BySlot(key)?.Item?.RowId,
                        "scrip" => GameData.Rules.Id("scripItems", key),
                        _ => null
                    };
                    Item? item = null;
                    if (id is > 0) items.TryGetRow(id.Value, out item);
                    costs.Add(new ShopCost(cost, key, item));
                }
                yield return new ShopOffer(index, listing, rewards, costs);
            }
        }
    }

    public IEnumerable<ShopExchange> Exchanges => Offers.Select(o =>
        new ShopExchange(this, o.Source,
            o.Rewards.Select(r => new ShopAmount(r.Item, r.ReceiveCount, r.ReceiveHq,
                RawId: r.ItemId)).ToArray(),
            o.Costs.Select(c => new ShopAmount(c.Item, c.Count, false, c.Collectability, c.RawId)).ToArray()));
    public IEnumerable<Item> Items => Exchanges.SelectMany(e => e.Rewards)
        .Select(r => r.Item).OfType<Item>().DistinctBy(i => i.RowId);
    LocalizedText? IShop.Name => Name;
    public IEnumerable<Level> Locations => Vendors.SelectMany(n => n.Locations).DistinctBy(l => l.RowId);

    public IEnumerable<ENpcBase> ENpcs => Vendors;
    public IEnumerable<ShopExchange> ShopListings => Exchanges;

    #endregion
}
