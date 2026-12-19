#nullable enable
using System.Collections.Generic;
using System.Linq;

namespace SaintCoinach.Xiv;

public sealed partial class CompanyCraftDraft
{
    public IEnumerable<CompanyCraftDraft_RequiredItems> Materials =>
        RequiredItems.Where(r => r.Count > 0 && r.RequiredItem != null);

    public IEnumerable<CompanyCraftSequence> UnlockedSequences =>
        Source.Sheet.Source.Game.GetSheet("CompanyCraftSequence", Source.Sheet.Language)
            .LookupAll(RowId, nameof(CompanyCraftSequence.CompanyCraftDraft))
            .Select(v => new CompanyCraftSequence(v)).Where(s => s.ResultItem != null);
}
