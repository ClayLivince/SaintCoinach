#nullable enable
using System.Linq;
using System.Collections.Generic;

namespace SaintCoinach.Xiv;

public sealed partial class AetherCurrent : ILocatable
{
    public IEnumerable<EObj> Objects => Source.Sheet.Source.Game.GetSheet("EObj", Source.Sheet.Language)
        .LookupAll(RowId, nameof(Xiv.EObj.Data)).Select(v => new EObj(v));
    public EObj? EObj => Objects.FirstOrDefault();
    public IEnumerable<Level> Locations => Objects.SelectMany(o => o.Locations);
}
