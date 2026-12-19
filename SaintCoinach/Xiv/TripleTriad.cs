#nullable enable
using System.Collections.Generic;
using System.Linq;
using SaintCoinach.Definitions;

namespace SaintCoinach.Xiv;

public sealed partial class TripleTriad : ILocatable
{
    public IEnumerable<ENpcBase> Opponents =>
        Source.Sheet.Source.Game.Tables.In(Source.Sheet.Language).FindNpcsWithData(RowId);
    public IEnumerable<TripleTriadCard> FixedCards => TripleTriadCards.Select(c => c.Fixed).OfType<TripleTriadCard>();
    public IEnumerable<TripleTriadCard> VariableCards => TripleTriadCards.Select(c => c.Variable).OfType<TripleTriadCard>();
    public IEnumerable<TripleTriadCard> Cards => FixedCards.Concat(VariableCards);
    public IEnumerable<TripleTriadRule> FixedRules => TripleTriadRule.OfType<TripleTriadRule>();
    public IEnumerable<Item> RewardItems => ItemPossibleReward.OfType<Item>();
    public string? PreviousQuestMode => Source.Sheet.Source.Game.Rules.Lookup("questPrerequisiteJoins", PreviousQuestJoin);
    public IEnumerable<Quest> RequiredQuests => PreviousQuest.OfType<Quest>();
    public IEnumerable<Level> Locations => Opponents.SelectMany(o => o.Locations).DistinctBy(l => l.RowId);

    public IEnumerable<ENpcBase> ENpcs => Opponents;
    public IEnumerable<TripleTriadCard> AllCards => Cards;

    public PrerequisiteQuestsRequirement QuestRequirement => new(PreviousQuestMode, RequiredQuests);
}
