#nullable enable
using System.Collections.Generic;
using SaintCoinach.Definitions;
using SaintCoinach.Ex;

namespace SaintCoinach.Xiv;

public sealed record TomestoneReward(string Column, string? Role, int? Slot, Item? Item, int Amount)
{
    public int Count => Amount;
}
