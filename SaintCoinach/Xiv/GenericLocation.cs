#nullable enable

namespace SaintCoinach.Xiv;

public sealed record GenericLocation(PlaceName? PlaceName, MapPosition Position)
{
    public GenericLocation(PlaceName? placeName, double x, double y) : this(placeName, new(x, y)) { }
    #region Properties

    public double MapX => Position.X;
    public double MapY => Position.Y;

    #endregion
}
