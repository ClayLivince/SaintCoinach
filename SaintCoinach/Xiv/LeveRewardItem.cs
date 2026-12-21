#nullable enable
using System.Collections.Generic;
using System.Linq;

namespace SaintCoinach.Xiv;

public sealed partial class LeveRewardItem
{
    #region Properties

    public IEnumerable<LeveRewardItem_RewardSets> Groups =>
        RewardSets.Where(r => r.ProbabilityPercent > 0 && r.LeveRewardItemGroup != null);

    public IEnumerable<LeveRewardItem_RewardSets> ItemGroups => Groups;

    #endregion
}
