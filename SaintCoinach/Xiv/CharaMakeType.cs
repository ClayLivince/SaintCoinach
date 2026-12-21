#nullable enable
using SaintCoinach.Ex;
using System.Linq;
using System.Collections.Generic;

namespace SaintCoinach.Xiv;

public sealed partial class CharaMakeType
{
    #region Properties

    public IEnumerable<(int Face, int Option, IconReference Icon, int Index)> FacialFeatureIcons
    {
        get
        {
            foreach (var (face, row) in FacialFeatureOption.Index())
            {
                IconReference?[] entries = [row.Option1, row.Option2, row.Option3, row.Option4,
                    row.Option5, row.Option6, row.Option7];
                foreach (var (option, icon) in entries.Index())
                    if (icon.HasValue) yield return (face, option, icon.Value, face * entries.Length + option);
            }
        }
    }

    public IEnumerable<(int Face, int Option, IconReference Icon, int Index)> FacialFeatureIcon => FacialFeatureIcons;

    #endregion
}
