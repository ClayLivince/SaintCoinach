#nullable enable
using System.Collections.Generic;
using System.Linq;

namespace SaintCoinach.Xiv;

public sealed partial class CompanyCraftProcess_SupplyItems
{
    public uint TotalQuantity => (uint)SetQuantity * SetsRequired;

    public ushort QuantityPerSet => SetQuantity;
    public ushort RequiredSets => SetsRequired;
}
