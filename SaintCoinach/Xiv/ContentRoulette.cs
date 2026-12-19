#nullable enable
using System.Linq;
using System.Collections.Generic;
using SaintCoinach.Definitions;
using SaintCoinach.Ex;

namespace SaintCoinach.Xiv;

public sealed partial class ContentRoulette : IItemSource
{
    public IEnumerable<TomestoneReward> TomestoneRewards =>
        Source.Sheet.Source.Game.Tables.In(Source.Sheet.Language).GetTomestones()
            .Rewards(RewardTomeA, RewardTomeB, RewardTomeC);
    public IEnumerable<TomestoneReward> FixedRewards => TomestoneRewards;
    public IEnumerable<Item> Items => FixedRewards.Select(r => r.Item).OfType<Item>();

    public IconReference? Icon => Image;
}
