#nullable enable
using System.Collections.Generic;
using System.Linq;

namespace SaintCoinach.Xiv;

public sealed partial class Materia
{
    #region Properties

    public IEnumerable<MateriaTier> Grades
    {
        get
        {
            var values = Value;
            foreach (var (tier, item) in Item.Index())
                if (item != null) yield return new(tier, item, values[tier]);
        }
    }

    public IEnumerable<MateriaTier> Items => Grades;

    #endregion
}
