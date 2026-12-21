#nullable enable
using System.Collections.Generic;
using System.Linq;

namespace SaintCoinach.Xiv;

public sealed partial class GCScripShopItem
{
    #region Properties

    public GCScripShopCategory? GCScripShopCategory =>
        GameData.Tables.GCScripShopCategory.TryGetRow(RowId, out var row) ? row : null;
    public GCShop? GCShop => GCScripShopCategory?.GrandCompany is { } company
        ? GameData.GetSheet<GCShop>()
            .LookupAll(company.RowId, nameof(Xiv.GCShop.GrandCompany)).FirstOrDefault()
        : null;

    public uint GCSealsCost => CostGCSeals;
    public ShopAmount Cost => new(GCScripShopCategory?.GrandCompany?.SealItem, CostGCSeals);
    public IEnumerable<IShop> Shops => GCShop is { } shop ? [shop] : [];

    #endregion
}
