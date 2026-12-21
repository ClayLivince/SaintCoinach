#nullable enable
using System.Linq;
using System.Collections.Generic;
using SaintCoinach.Ex;

namespace SaintCoinach.Xiv;

public sealed partial class ContentRoulette : IItemSource
{
    #region Properties

    public IEnumerable<TomestoneReward> TomestoneRewards =>
        GameData.Tables.GetTomestones()
            .Rewards(RewardTomeA, RewardTomeB, RewardTomeC);
    public IEnumerable<TomestoneReward> FixedRewards => TomestoneRewards;
    public IEnumerable<Item> Items => FixedRewards.Select(r => r.Item).OfType<Item>();

    public IconReference? Icon => Image;

    #endregion
}
