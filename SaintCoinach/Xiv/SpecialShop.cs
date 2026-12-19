#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using SaintCoinach.Definitions;

namespace SaintCoinach.Xiv;

public sealed partial class SpecialShop : IShop
{
    private SheetCatalog ShopTables => Source.Sheet.Source.Game.Tables.In(Source.Sheet.Language);
    public IEnumerable<ENpcBase> Vendors => ShopTables.ShopNpcs(RowId);

    public IEnumerable<ShopOffer> Offers
    {
        get
        {
            var table = Source.Sheet;
            var game = table.Source.Game;
            var language = table.Language;
            var items = game.Tables.In(language).Item;
            var tomestones = game.Tables.In(language).GetTomestones();
            var listings = Listing;
            for (int index = 0; index < listings.Count; index++)
            {
                var listing = listings[index];
                var rewards = listing.Receives.Where(r => r.ReceiveCount > 0 &&
                    DefinedValue.Key(r.Source[nameof(r.Item)].Raw) is > 0).ToArray();
                if (rewards.Length == 0) continue;
                var costs = new List<ShopCost>();
                foreach (var cost in listing.Costs)
                {
                    if (cost.CurrencyCost == 0 || DefinedValue.Key(cost.Source[nameof(cost.Item)].Raw) is not int key || key == 0)
                        continue;
                    // Interpret each cost independently. Never confuse a new currency key with an Item ID.
                    int? id = game.Rules.Lookup("shopCostKinds", cost.CostType) switch
                    {
                        "item" => key,
                        "tomestone" => tomestones.BySlot(key)?.Item?.RowId,
                        "scrip" => game.Rules.Id("scripItems", key),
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
                RawId: DefinedValue.Key(r.Source[nameof(r.Item)].Raw))).ToArray(),
            o.Costs.Select(c => new ShopAmount(c.Item, c.Count, false, c.Collectability, c.RawId)).ToArray()));
    public IEnumerable<Item> Items => Exchanges.SelectMany(e => e.Rewards)
        .Select(r => r.Item).OfType<Item>().DistinctBy(i => i.RowId);
    LocalizedText? IShop.Name => Name;
    public IEnumerable<Level> Locations => Vendors.SelectMany(n => n.Locations).DistinctBy(l => l.RowId);

    public IEnumerable<ENpcBase> ENpcs => Vendors;
    public IEnumerable<ShopExchange> ShopListings => Exchanges;
}
