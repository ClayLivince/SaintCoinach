#nullable enable
using System.Collections.Generic;
using System.Linq;
using SaintCoinach.Definitions;

namespace SaintCoinach.Xiv;

public sealed partial class TripleTriadRow
{
    public IEnumerable<ENpcBaseRow> Opponents =>
        Source.Sheet.Source.Game.Tables.In(Source.Sheet.Language).FindNpcsWithData(RowId);
    public IEnumerable<TripleTriadCardRow> FixedCards => TripleTriadCards.Select(c => c.Fixed).OfType<TripleTriadCardRow>();
    public IEnumerable<TripleTriadCardRow> VariableCards => TripleTriadCards.Select(c => c.Variable).OfType<TripleTriadCardRow>();
    public IEnumerable<TripleTriadCardRow> Cards => FixedCards.Concat(VariableCards);
    public IEnumerable<TripleTriadRuleRow> FixedRules => TripleTriadRule.OfType<TripleTriadRuleRow>();
    public IEnumerable<ItemRow> RewardItems => ItemPossibleReward.OfType<ItemRow>();
    public string? PreviousQuestMode => Source.Sheet.Source.Game.Rules.Lookup("questPrerequisiteJoins", PreviousQuestJoin);
    public IEnumerable<QuestRow> RequiredQuests => PreviousQuest.OfType<QuestRow>();
}

public sealed partial class TripleTriadCardRow
{
    public TripleTriadCardResidentRow? Stats =>
        Source.Sheet.Source.Game.Tables.In(Source.Sheet.Language).TripleTriadCardResident.TryGetRow(RowId, out var row)
            ? row : null;

    public IconReference? CardIcon => IconFor("card");
    public IconReference? PlateIcon => IconFor("plate");

    private IconReference? IconFor(string kind) =>
        RowId > 0 && Source.Sheet.Source.Game.Rules.Id("cardIconOffsets", kind) is int offset
            ? new IconReference(offset + RowId) : null;
}
