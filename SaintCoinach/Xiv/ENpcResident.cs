#nullable enable
using System.Collections.Generic;
using System.Linq;
using SaintCoinach.Ex;

namespace SaintCoinach.Xiv;

public sealed partial class ENpcResident : ILocatable
{
    #region Properties

    public ENpcBase? Npc =>
        GameData.Tables.ENpcBase.TryGetRow(RowId, out var row) ? row : null;

    public IEnumerable<Level> Locations => Npc?.Locations ?? [];
    public string DisplayPlural => GameData.Language == Ex.Language.Japanese ? Singular.ToString() : Plural.ToString();

    public ENpcBase? Base => Npc;

    #endregion
}
