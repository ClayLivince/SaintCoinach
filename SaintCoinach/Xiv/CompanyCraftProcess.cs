#nullable enable
using System.Collections.Generic;
using System.Linq;

namespace SaintCoinach.Xiv;

public sealed partial class CompanyCraftProcess
{
    public IEnumerable<CompanyCraftProcess_SupplyItems> Requests =>
        SupplyItems.Where(r => r.SetQuantity > 0 && r.SetsRequired > 0 && r.SupplyItem != null);
}
