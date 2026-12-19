#nullable enable
using System.Linq;
using System.Collections.Generic;

namespace SaintCoinach.Xiv;

public sealed partial class GatheringNotebookList
{
    public IEnumerable<GatheringItem> Items => GatheringItem.OfType<GatheringItem>();
}
