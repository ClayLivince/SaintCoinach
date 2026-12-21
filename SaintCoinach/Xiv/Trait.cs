#nullable enable
using SaintCoinach.Ex;

namespace SaintCoinach.Xiv;

public sealed partial class Trait
{
    #region Properties

    public TraitTransient? Details =>
        GameData.Tables.TraitTransient.TryGetRow(RowId, out var row) ? row : null;
    public LocalizedText? Description => Details?.Description;

    #endregion
}
