#nullable enable
using System.Collections.Generic;
using System.Linq;

namespace SaintCoinach.Xiv;

// Tier is the zero-based slot exported by Garland. Missing slots must not renumber later grades.
public sealed record MateriaGrade(int Tier, ItemRow Item, short Value)
{
    public int Grade => Tier + 1;
}

public sealed partial class MateriaRow
{
    public IEnumerable<MateriaGrade> Grades
    {
        get
        {
            var values = Value;
            foreach (var (tier, item) in Item.Index())
                if (item != null) yield return new(tier, item, values[tier]);
        }
    }
}
