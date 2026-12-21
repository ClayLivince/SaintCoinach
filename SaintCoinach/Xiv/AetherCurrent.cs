#nullable enable
using System.Linq;
using System.Collections.Generic;

namespace SaintCoinach.Xiv;

public sealed partial class AetherCurrent : ILocatable
{
    #region Properties

    public IEnumerable<EObj> Objects => GameData.GetSheet<EObj>()
        .LookupAll(RowId, nameof(Xiv.EObj.Data));
    public EObj? EObj => Objects.FirstOrDefault();
    public IEnumerable<Level> Locations => Objects.SelectMany(o => o.Locations);

    #endregion
}
