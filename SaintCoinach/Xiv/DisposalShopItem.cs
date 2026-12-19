#nullable enable
using System.Collections.Generic;

namespace SaintCoinach.Xiv;

public sealed partial class DisposalShopItem
{
    public DisposalShop? DisposalShop =>
        Source.Sheet.Source.Game.Tables.In(Source.Sheet.Language).DisposalShop.TryGetRow(RowId, out var row) ? row : null;

    public Item? Item => ItemReceived;
    public IEnumerable<IShop> Shops => DisposalShop is { } shop ? [shop] : [];

    public ShopAmount Cost => new(ItemDisposed, 1, DisposedHQ);
}
