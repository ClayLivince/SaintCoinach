#nullable enable
using System.Collections.Generic;

namespace SaintCoinach.Xiv;

public sealed partial class CraftType
{
    public ClassJob? ClassJob
    {
        get
        {
            return GameData.Rules.Id("craftJobs", RowId) is int job &&
                GameData.Tables.ClassJob.TryGetRow(job, out var row) ? row : null;
        }
    }
}
