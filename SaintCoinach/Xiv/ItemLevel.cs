#nullable enable

namespace SaintCoinach.Xiv;

public sealed partial class ItemLevel
{
    public override string ToString() => RowId.ToString(System.Globalization.CultureInfo.InvariantCulture);
}
