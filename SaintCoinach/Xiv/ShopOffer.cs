#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using SaintCoinach.Definitions;

namespace SaintCoinach.Xiv;

public sealed record ShopOffer(int Index, SpecialShop_Listing Source,
    IReadOnlyList<SpecialShop_Listing_Receives> Rewards, IReadOnlyList<ShopCost> Costs);
