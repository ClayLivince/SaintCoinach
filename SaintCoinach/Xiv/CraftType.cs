#nullable enable
using System.Collections.Generic;

namespace SaintCoinach.Xiv;

public sealed partial class CraftType
{
    public ClassJob? ClassJob
    {
        get
        {
            var game = Source.Sheet.Source.Game;
            return game.Rules.Id("craftJobs", RowId) is int job &&
                game.Tables.In(Source.Sheet.Language).ClassJob.TryGetRow(job, out var row) ? row : null;
        }
    }
}
