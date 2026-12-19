#nullable enable
using System.Collections.Generic;

namespace SaintCoinach.Xiv;

public sealed record RecipeRequirements(long Difficulty, long Quality, long Durability)
{
    public RecipeLevelTable? RecipeLevelTable { get; init; }
}
