#nullable enable
using System.Collections.Generic;
using System.Linq;

namespace SaintCoinach.Xiv;

// Tier is the zero-based slot exported by Garland. Missing slots must not renumber later grades.
public sealed record MateriaTier(int Tier, Item Item, short Value)
{
    public int Grade => Tier + 1;
}
