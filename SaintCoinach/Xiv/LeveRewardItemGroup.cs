#nullable enable
using System.Collections.Generic;
using System.Linq;
using SaintCoinach.Definitions;

namespace SaintCoinach.Xiv;

public sealed partial class LeveRewardItemGroup
{
    public IEnumerable<LeveRewardItemGroup_Rewards> Items => Rewards.Where(r => r.Count > 0 && r.Item != null);
}
