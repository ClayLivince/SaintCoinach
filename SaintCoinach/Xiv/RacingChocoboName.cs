#nullable enable
using System.Linq;
using System.Collections.Generic;

namespace SaintCoinach.Xiv;

public sealed partial class RacingChocoboName
{
    public IEnumerable<RacingChocoboNameInfo> InfoRows =>
        Source.Sheet.Source.Game.GetSheet("RacingChocoboNameInfo", Source.Sheet.Language)
            .LookupAll(RowId, nameof(RacingChocoboNameInfo.Name)).Select(v => new RacingChocoboNameInfo(v));
    public RacingChocoboNameInfo? Info => InfoRows.FirstOrDefault();
    public RacingChocoboNameCategory? Category => Info?.RacingChocoboNameCategory;
}
