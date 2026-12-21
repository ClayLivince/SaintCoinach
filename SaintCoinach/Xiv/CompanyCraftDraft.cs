#nullable enable
using System.Collections.Generic;
using System.Linq;

namespace SaintCoinach.Xiv;

public sealed partial class CompanyCraftDraft
{
    #region Properties

    public IEnumerable<CompanyCraftDraft_RequiredItems> Materials =>
        RequiredItems.Where(r => r.Count > 0 && r.RequiredItem != null);

    public IEnumerable<CompanyCraftSequence> UnlockedSequences =>
        GameData.GetSheet<CompanyCraftSequence>()
            .LookupAll(RowId, nameof(CompanyCraftSequence.CompanyCraftDraft)).Where(s => s.ResultItem != null);

    #endregion
}
