#nullable enable
using System.Collections.Generic;
using System.Linq;

namespace SaintCoinach.Xiv;

public sealed class QuestRewards(Quest quest)
{
    #region Properties

    public Quest Quest { get; } = quest;
    public ClassJob? ClassJob => Quest.ClassJobUnlock;
    public uint Gil => Quest.GilReward;
    public ushort ExpFactor => Quest.ExpFactor;
    public Emote? Emote => Quest.EmoteReward;
    public Action? Action => Quest.ActionReward;
    public IEnumerable<GeneralAction> GeneralActions => Quest.GeneralActionReward.OfType<GeneralAction>();
    public GeneralAction? GeneralAction => GeneralActions.FirstOrDefault();
    public InstanceContent? InstanceContent => Quest.InstanceContentUnlock;
    public byte Reputation => Quest.ReputationReward;
    public QuestRewardOther? QuestRewardOther => Quest.OtherReward;

    // Distinct optional pools and job-specific subrows must not collapse into a single choice.
    public IEnumerable<QuestRewardItemGroup> Items
    {
        get
        {
            foreach (var group in Quest.ItemRewards.GroupBy(r => (r.Mode, r.IsOptional,
                Job: r.Category?.RowId, JobSlot: r.Category == null ? -1 : r.Slot, r.JobSubId)))
                yield return new(group.Key.Mode, group.First().Category, group.ToArray());
        }
    }

    #endregion
}
