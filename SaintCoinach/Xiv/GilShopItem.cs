#nullable enable
using System.Collections.Generic;
using System.Linq;

namespace SaintCoinach.Xiv;

public sealed partial class GilShopItem
{
    #region Properties

    public uint? Price => Item?.PriceMid;
    public GilShop? GilShop =>
        GameData.Tables.GilShop.TryGetRow(RowId, out var row) ? row : null;
    public IEnumerable<IShop> Shops => GilShop is { } shop ? [shop] : [];

    public ShopAmount? Cost => Price is uint price ? new(GilShop?.Currency, price) : null;

    #endregion
}
