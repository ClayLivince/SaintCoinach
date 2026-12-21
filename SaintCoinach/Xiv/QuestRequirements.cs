#nullable enable
using System.Collections.Generic;

namespace SaintCoinach.Xiv;

public sealed class QuestRequirements(Quest quest)
{
    #region Properties

    public Quest Quest { get; } = quest;
    public IEnumerable<QuestJobGate> ClassJobs => Quest.JobRequirements;
    public DutyRequirement InstanceContent => new(Quest.RequiredDutyMode, Quest.RequiredDuties);
    public PrerequisiteQuestsRequirement PreviousQuest => new(Quest.PreviousQuestMode, Quest.PreviousQuests);
    public byte QuestLevelOffset => Quest.QuestLevelOffset;
    public IEnumerable<Quest> QuestExclusion => Quest.ExcludedQuests;
    public GrandCompany? GrandCompany => Quest.GrandCompany;
    public GrandCompanyRank? GrandCompanyRank => Quest.GrandCompanyRank;
    public ushort StartBell => Quest.BellStart;
    public ushort EndBell => Quest.BellEnd;
    public BeastReputationRank? BeastReputationRank => Quest.BeastReputationRank;
    public Mount? Mount => Quest.MountRequired;
    public bool RequiresHousing => Quest.IsHouseRequired;

    #endregion
}
