#nullable enable

namespace SaintCoinach.Xiv;

public sealed partial class SpearfishingItem
{
    public int? ItemLevel => GatheringItemLevel?.RowId;
}
