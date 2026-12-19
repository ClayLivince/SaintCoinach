#nullable enable
using System.Collections.Generic;
using System.Linq;
using SaintCoinach.Definitions;

namespace SaintCoinach.Xiv;

public sealed partial class GilShopItem
{
    public uint? Price => Item?.PriceMid;
    public GilShop? GilShop =>
        Source.Sheet.Source.Game.Tables.In(Source.Sheet.Language).GilShop.TryGetRow(RowId, out var row) ? row : null;
    public IEnumerable<IShop> Shops => GilShop is { } shop ? [shop] : [];

    public ShopAmount? Cost => Price is uint price ? new(GilShop?.Currency, price) : null;
}
