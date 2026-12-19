#nullable enable
using System.Collections.Generic;
using System.Linq;
using SaintCoinach.Definitions;

namespace SaintCoinach.Xiv;

public sealed partial class GCShop : IShop
{
    private SheetCatalog ShopTables => Source.Sheet.Source.Game.Tables.In(Source.Sheet.Language);
    public IEnumerable<ENpcBase> Vendors => ShopTables.ShopNpcs(RowId);
    public IEnumerable<GCScripShopCategory> Categories => GrandCompany is { } company
        ? Source.Sheet.Source.Game.GetSheet("GCScripShopCategory", Source.Sheet.Language)
            .LookupAll(company.RowId, nameof(GCScripShopCategory.GrandCompany))
            .Select(v => new GCScripShopCategory(v)) : [];
    public IEnumerable<GCScripShopItem> Offers => Categories.SelectMany(c => c.Offers);

    public override string ToString() => GrandCompany?.ToString() ?? base.ToString();
    public IEnumerable<ShopExchange> Exchanges => Offers.Select(o =>
        new ShopExchange(this, o, [new(o.Item, 1)], [o.Cost]));
    public IEnumerable<Item> Items => Exchanges.SelectMany(e => e.Rewards)
        .Select(r => r.Item).OfType<Item>().DistinctBy(i => i.RowId);
    LocalizedText? IShop.Name => GrandCompany?.Singular;
    public IEnumerable<Level> Locations => Vendors.SelectMany(n => n.Locations).DistinctBy(l => l.RowId);

    public IEnumerable<ENpcBase> ENpcs => Vendors;
    public IEnumerable<ShopExchange> ShopListings => Exchanges;
}
