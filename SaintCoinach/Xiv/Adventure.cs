#nullable enable
using SaintCoinach.Ex;
using System.Collections.Generic;

namespace SaintCoinach.Xiv;

public sealed partial class Adventure : ILocatable
{
    #region Properties

    public IEnumerable<Level> Locations => Level is { } level ? [level] : [];

    public IconReference? ListIcon => IconList;
    public IconReference? DiscoveredIcon => IconDiscovered;
    public IconReference? UndiscoveredIcon => IconUndiscovered;

    #endregion
}
