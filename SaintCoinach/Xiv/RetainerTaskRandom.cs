#nullable enable
using System.Collections.Generic;

namespace SaintCoinach.Xiv;

public sealed partial class RetainerTaskRandom : IItemSource
{
    // Random ventures have no deterministic reward in the client table.
    public IEnumerable<Item> Items => [];
}
