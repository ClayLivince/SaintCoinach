#nullable enable
using System.Collections.Generic;

namespace SaintCoinach.Xiv;

public sealed partial class DisposalShopItem
{
    #region Properties

    public DisposalShop? DisposalShop =>
        GameData.Tables.DisposalShop.TryGetRow(RowId, out var row) ? row : null;

    public Item? Item => ItemReceived;
    public IEnumerable<IShop> Shops => DisposalShop is { } shop ? [shop] : [];

    public ShopAmount Cost => new(ItemDisposed, 1, DisposedHQ);

    #endregion
}
