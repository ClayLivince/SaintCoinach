#nullable enable
using System.Collections.Generic;
using System.Linq;
using SaintCoinach.Definitions;

namespace SaintCoinach.Xiv;

public sealed record GatheringSlot(int Index, int SourceId, GatheringItem? Gathering,
    SpearfishingItem? Spearfishing, Item? Item, EventItem? EventItem)
{
    public GatheringItemLevelConvertTable? Level => Gathering?.GatheringItemLevel ?? Spearfishing?.GatheringItemLevel;
    public byte Stars => Level?.Stars ?? 0;
}
