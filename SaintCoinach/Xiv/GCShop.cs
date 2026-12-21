#nullable enable
using System.Collections.Generic;
using System.Linq;
using SaintCoinach.Ex;

namespace SaintCoinach.Xiv;

public sealed partial class GCShop : IShop
{
    private SheetCatalog ShopTables => GameData.Tables;
    public IEnumerable<ENpcBase> Vendors => ShopTables.ShopNpcs(RowId);
    public IEnumerable<GCScripShopCategory> Categories => GrandCompany is { } company
        ? GameData.GetSheet<GCScripShopCategory>()
            .LookupAll(company.RowId, nameof(GCScripShopCategory.GrandCompany)) : [];
    public IEnumerable<GCScripShopItem> Offers => Categories.SelectMany(c => c.Offers);

    public override string ToString() => GrandCompany?.ToString() ?? base.ToString();
    #region Properties

    public IEnumerable<ShopExchange> Exchanges => Offers.Select(o =>
        new ShopExchange(this, o, [new(o.Item, 1)], [o.Cost]));
    public IEnumerable<Item> Items => Exchanges.SelectMany(e => e.Rewards)
        .Select(r => r.Item).OfType<Item>().DistinctBy(i => i.RowId);
    LocalizedText? IShop.Name => GrandCompany?.Singular;
    public IEnumerable<Level> Locations => Vendors.SelectMany(n => n.Locations).DistinctBy(l => l.RowId);

    public IEnumerable<ENpcBase> ENpcs => Vendors;
    public IEnumerable<ShopExchange> ShopListings => Exchanges;

    #endregion
}
