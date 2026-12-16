#nullable enable
using SaintCoinach.Ex;

namespace SaintCoinach.Xiv;

public sealed partial class CompanionRow
{
    // Combat stats, strengths, skill and descriptions share the companion's row ID.
    public CompanionTransientRow? Details =>
        Source.Sheet.Source.Game.Tables.In(Source.Sheet.Language).CompanionTransient.TryGetRow(RowId, out var row)
            ? row : null;

    public string DisplayPlural => Source.Sheet.Language == Language.Japanese ? Singular.ToString() : Plural.ToString();
}
