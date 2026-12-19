#nullable enable
using System.Collections.Generic;
using System.Linq;
using SaintCoinach.Definitions;

namespace SaintCoinach.Xiv;

public sealed partial class SpearfishingNotebook
{
    public MapPosition? Position => X == 0 && Y == 0 ? null : TerritoryType?.Map?.FromPixels(X, Y, false);
}
