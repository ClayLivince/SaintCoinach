#nullable enable
using System.Collections.Generic;
using System.Linq;
using SaintCoinach.Definitions;

namespace SaintCoinach.Xiv;

public sealed partial class ENpcResident : ILocatable
{
    public ENpcBase? Npc =>
        Source.Sheet.Source.Game.Tables.In(Source.Sheet.Language).ENpcBase.TryGetRow(RowId, out var row) ? row : null;

    public IEnumerable<Level> Locations => Npc?.Locations ?? [];
    public string DisplayPlural => Source.Sheet.Language == Ex.Language.Japanese ? Singular.ToString() : Plural.ToString();

    public ENpcBase? Base => Npc;
}
