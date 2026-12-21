#nullable enable
using System.Collections.Generic;
using System.Linq;
using SaintCoinach.Ex;

namespace SaintCoinach.Xiv;

public sealed partial class FishingSpot : IItemSource
{
    #region Properties

    public IEnumerable<Item> Items => Item.OfType<Item>();
    public MapPosition? Position => X == 0 && Z == 0 ? null : TerritoryType?.Map?.FromPixels(X, Z);
    public IEnumerable<GenericLocation> Locations
    {
        get { if (Position is { } p) yield return new(PlaceName ?? PlaceNameSub ?? PlaceNameMain, p); }
    }

    public LocalizedText OnReachBigFish => BigFishOnReach;
    public LocalizedText OnEndBigFish => BigFishOnEnd;
    public double MapX => Position?.X ?? double.NaN;
    public double MapY => Position?.Y ?? double.NaN;

    #endregion
}
