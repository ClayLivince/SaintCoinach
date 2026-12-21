#nullable enable
using System.Collections.Generic;
using System.Linq;

namespace SaintCoinach.Xiv;

public sealed partial class GCScripShopCategory
{
    public IEnumerable<GCScripShopItem> Offers =>
        GameData.Tables.GCScripShopItem.GetOrEmpty(RowId)
            .Where(o => o.Item != null).OrderBy(o => o.SortKey);
}
