#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using SaintCoinach.Definitions;

namespace SaintCoinach.Xiv;

public sealed record ShopCost(SpecialShop_Listing_Costs Source, int RawId, Item? Item)
{
    public uint Count => Source.CurrencyCost;
    public byte CostType => Source.CostType;
    public ushort Collectability => Source.CollectabilityCost;
}
