#nullable enable
using System.Collections.Generic;
using System.Linq;

namespace SaintCoinach.Xiv;

public sealed record QuestPayout(Item? Item, int RawId, uint Amount, string Mode, int Slot,
    bool? IsHighQuality = null, Stain? Stain = null, ClassJobCategory? Category = null,
    IReadOnlyList<byte>? AmountsByRank = null)
{
    #region Properties

    public bool? IsHq => IsHighQuality;
    public IReadOnlyList<uint> Counts => AmountsByRank == null ? [Amount] :
        AmountsByRank.Select(value => (uint)value).ToArray();
    public bool IsOptional { get; init; }
    public int? JobSubId { get; init; }
    public ClassJobCategory? ClassJobCategory => Category;

    #endregion
}
