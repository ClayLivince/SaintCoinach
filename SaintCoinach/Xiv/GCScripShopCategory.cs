#nullable enable
using System.Collections.Generic;
using System.Linq;
using SaintCoinach.Definitions;

namespace SaintCoinach.Xiv;

public sealed partial class GCScripShopCategory
{
    public IEnumerable<GCScripShopItem> Offers =>
        Source.Sheet.Source.Game.Tables.In(Source.Sheet.Language).GCScripShopItem.GetOrEmpty(RowId)
            .Where(o => o.Item != null).OrderBy(o => o.SortKey);
}
