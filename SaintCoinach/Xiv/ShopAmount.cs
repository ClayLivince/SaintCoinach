#nullable enable

namespace SaintCoinach.Xiv;

public sealed record ShopAmount(Item? Item, uint Count, bool IsHq = false,
    ushort CollectabilityRating = 0, int? RawId = null)
{
    public override string ToString() => $"{Item?.ToString() ?? RawId?.ToString() ?? "?"}{(IsHq ? " HQ" : "")} × {Count}";
}
