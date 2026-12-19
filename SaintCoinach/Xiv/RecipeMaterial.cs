#nullable enable
using System.Collections.Generic;

namespace SaintCoinach.Xiv;

public sealed record RecipeMaterial(int Index, Item Item, int Amount, bool IsCrystal, double QualityPerItem)
{
    public int Count => Amount;
}
