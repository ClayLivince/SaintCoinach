#nullable enable
using System.Collections.Generic;
using System.Linq;
using SaintCoinach.Definitions;

namespace SaintCoinach.Xiv;

public sealed partial class CraftLeve
{
    public IEnumerable<CraftLeve_Items> Deliveries => Items.Where(i => i.Count > 0 && i.Item != null);
}
