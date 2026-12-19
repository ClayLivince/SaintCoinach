#nullable enable
using System.Collections.Generic;
using SaintCoinach.Definitions;

namespace SaintCoinach.Xiv;

public sealed record ShopExchange(IShop Shop, TypedRecord Listing,
    IReadOnlyList<ShopAmount> Rewards, IReadOnlyList<ShopAmount> Costs)
{
    public Quest? Quest => (Listing as SpecialShop_Listing)?.Quest;
    public IEnumerable<IShop> Shops => [Shop];
    public SpecialShop? SpecialShop => Shop as SpecialShop;
}
