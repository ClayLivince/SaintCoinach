#nullable enable
using System.Linq;
using System.Collections.Generic;

namespace SaintCoinach.Xiv;

public sealed partial class RacingChocoboName
{
    #region Properties

    public IEnumerable<RacingChocoboNameInfo> InfoRows =>
        GameData.GetSheet<RacingChocoboNameInfo>()
            .LookupAll(RowId, nameof(RacingChocoboNameInfo.Name));
    public RacingChocoboNameInfo? Info => InfoRows.FirstOrDefault();
    public RacingChocoboNameCategory? Category => Info?.RacingChocoboNameCategory;

    #endregion
}
