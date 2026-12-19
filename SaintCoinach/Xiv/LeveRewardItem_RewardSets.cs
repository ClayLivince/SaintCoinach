#nullable enable
using System.Collections.Generic;
using System.Linq;
using SaintCoinach.Definitions;

namespace SaintCoinach.Xiv;

public sealed partial class LeveRewardItem_RewardSets
{
    public double Probability => ProbabilityPercent / 100d;
    public IEnumerable<LeveRewardItemGroup_Rewards> Items => LeveRewardItemGroup?.Items ?? [];

    // Equal weights within a group are an export assumption. Do not normalize partial reward tables.
    public double? EstimatedItemProbability => Items.Count() is > 0 and var count ? Probability / count : null;

    public LeveRewardItemGroup? Value => LeveRewardItemGroup;
}
