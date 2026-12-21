#nullable enable
using System.Collections.Generic;
using System.Linq;
using SaintCoinach.Ex;

namespace SaintCoinach.Xiv;

public sealed partial class GilShop : IShop
{
    #region Properties

    private SheetCatalog ShopTables => GameData.Tables;
    public IEnumerable<ENpcBase> Vendors => ShopTables.ShopNpcs(RowId);
    public IEnumerable<GilShopItem> Offers => ShopTables.GilShopItem.GetOrEmpty(RowId).Where(o => o.Item != null);
    public Item? Currency => GameData.Rules.Id("currencyItems", "gil") is int id &&
        ShopTables.Item.TryGetRow(id, out var item) ? item : null;
    public IEnumerable<ShopExchange> Exchanges => Offers.Select(o =>
        new ShopExchange(this, o, [new(o.Item, 1, o.IsHQ)], [o.Cost!]));
    public IEnumerable<Item> Items => Exchanges.SelectMany(e => e.Rewards)
        .Select(r => r.Item).OfType<Item>().DistinctBy(i => i.RowId);
    LocalizedText? IShop.Name => Name;
    public IEnumerable<Level> Locations => Vendors.SelectMany(n => n.Locations).DistinctBy(l => l.RowId);

    public IEnumerable<ENpcBase> ENpcs => Vendors;
    public IEnumerable<ShopExchange> ShopListings => Exchanges;

    #endregion
}
