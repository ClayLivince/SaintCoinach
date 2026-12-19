#nullable enable
using SaintCoinach.Definitions;

namespace SaintCoinach.Xiv;

public sealed partial class Trait
{
    public TraitTransient? Details =>
        Source.Sheet.Source.Game.Tables.In(Source.Sheet.Language).TraitTransient.TryGetRow(RowId, out var row) ? row : null;
    public LocalizedText? Description => Details?.Description;
}
