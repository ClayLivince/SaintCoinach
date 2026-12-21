#nullable enable
using System.Collections.Generic;
using System.Linq;
using SaintCoinach.Ex;

namespace SaintCoinach.Xiv;

public sealed partial class Level
{
    internal static IEnumerable<Level> ForObject(DefinedValue source)
    {
        var levels = source.Sheet.GameData.GetSheet<Level>();
        foreach (var level in levels.LookupAll(source.RowId, nameof(Object)))
            if (level.Object.Link?.Sheet.Name == source.Sheet.Name)
                yield return level;
    }

    #region Properties

    public MapPosition? Position => Map?.FromWorld(X, Z);

    public PlaceName? PlaceName => Map?.PlaceName;
    public GenericLocation? Location => Position is { } position ? new(PlaceName, position) : null;

    public double MapX => Position?.X ?? double.NaN;
    public double MapY => Position?.Y ?? double.NaN;

    #endregion
}
