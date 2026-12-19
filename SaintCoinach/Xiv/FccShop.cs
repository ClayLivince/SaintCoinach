#nullable enable
using System.Collections.Generic;
using System.Linq;
using SaintCoinach.Definitions;

namespace SaintCoinach.Xiv;

public sealed partial class FccShop : IShop
{
    private SheetCatalog ShopTables => Source.Sheet.Source.Game.Tables.In(Source.Sheet.Language);
    public IEnumerable<ENpcBase> Vendors => ShopTables.ShopNpcs(RowId);
    public IEnumerable<FccShop_ItemData> Offers => ItemData.Where(o => o.Item != null);
    public Item? CreditDisplayProxy => Source.Sheet.Source.Game.Rules.Id("currencyItems", "companyCreditProxy") is int id &&
        ShopTables.Item.TryGetRow(id, out var item) ? item : null;
    public IEnumerable<ShopExchange> Exchanges => Offers.Select(o =>
        new ShopExchange(this, o, [new(o.Item, 1)], [new(CreditDisplayProxy, o.Cost)]));
    public IEnumerable<Item> Items => Exchanges.SelectMany(e => e.Rewards)
        .Select(r => r.Item).OfType<Item>().DistinctBy(i => i.RowId);
    LocalizedText? IShop.Name => Name;
    public IEnumerable<Level> Locations => Vendors.SelectMany(n => n.Locations).DistinctBy(l => l.RowId);
    public int ItemCount => ItemData.Count;

    public IEnumerable<ENpcBase> ENpcs => Vendors;
    public IEnumerable<ShopExchange> ShopListings => Exchanges;
}
