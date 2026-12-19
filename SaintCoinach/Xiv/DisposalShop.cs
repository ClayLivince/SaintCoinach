#nullable enable
using System.Collections.Generic;
using System.Linq;
using SaintCoinach.Definitions;

namespace SaintCoinach.Xiv;

public sealed partial class DisposalShop : IShop
{
    private SheetCatalog ShopTables => Source.Sheet.Source.Game.Tables.In(Source.Sheet.Language);
    public IEnumerable<ENpcBase> Vendors => ShopTables.ShopNpcs(RowId);
    public IEnumerable<DisposalShopItem> Offers =>
        ShopTables.DisposalShopItem.GetOrEmpty(RowId).Where(o => o.ItemReceived != null);
    public IEnumerable<ShopExchange> Exchanges => Offers.Select(o =>
        new ShopExchange(this, o, [new(o.ItemReceived, o.QuantityReceived, o.ReceivedHQ)], [o.Cost]));
    public IEnumerable<Item> Items => Exchanges.SelectMany(e => e.Rewards)
        .Select(r => r.Item).OfType<Item>().DistinctBy(i => i.RowId);
    LocalizedText? IShop.Name => ShopName;
    public IEnumerable<Level> Locations => Vendors.SelectMany(n => n.Locations).DistinctBy(l => l.RowId);

    public IEnumerable<ENpcBase> ENpcs => Vendors;
    public IEnumerable<ShopExchange> ShopListings => Exchanges;
}
