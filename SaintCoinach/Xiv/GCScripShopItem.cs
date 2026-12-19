#nullable enable
using System.Collections.Generic;
using System.Linq;

namespace SaintCoinach.Xiv;

public sealed partial class GCScripShopItem
{
    public GCScripShopCategory? GCScripShopCategory =>
        Source.Sheet.Source.Game.Tables.In(Source.Sheet.Language).GCScripShopCategory.TryGetRow(RowId, out var row) ? row : null;
    public GCShop? GCShop => GCScripShopCategory?.GrandCompany is { } company
        ? Source.Sheet.Source.Game.GetSheet(nameof(GCShop), Source.Sheet.Language)
            .LookupAll(company.RowId, nameof(Xiv.GCShop.GrandCompany)).Select(v => new GCShop(v)).FirstOrDefault()
        : null;

    public uint GCSealsCost => CostGCSeals;
    public ShopAmount Cost => new(GCScripShopCategory?.GrandCompany?.SealItem, CostGCSeals);
    public IEnumerable<IShop> Shops => GCShop is { } shop ? [shop] : [];
}
