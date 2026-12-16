#nullable enable
using System.Collections.Generic;
using System.Linq;
using SaintCoinach.Definitions;

namespace SaintCoinach.Xiv;

public sealed record QuestJobGate(ClassJobCategoryRow Category, ushort Level);
public sealed record QuestPayout(ItemRow? Item, int RawId, uint Amount, string Mode, int Slot,
    bool? IsHighQuality = null, StainRow? Stain = null, ClassJobCategoryRow? Category = null,
    IReadOnlyList<byte>? AmountsByRank = null);

public sealed partial class QuestRow
{
    private XivRules Rules => Source.Sheet.Source.Game.Rules;
    public string? RepeatSchedule => IsRepeatable ? Rules.Lookup("questRepeatIntervals", RepeatIntervalType) : null;
    public string? PreviousQuestMode => Rules.Lookup("questPrerequisiteJoins", PreviousQuestJoin);
    public string? RewardMode => Rules.Lookup("questRewardModes", ItemRewardType);
    public ENpcResidentRow? IssuerNpc => Resident(IssuerStart);
    public ENpcResidentRow? TargetNpc => Resident(TargetEnd);
    private static ENpcResidentRow? Resident(DefinedValue value) =>
        value.Link is { Sheet.Name: "ENpcResident" } npc ? new ENpcResidentRow(npc) : null;

    // PreviousQuest[0..] are separated by an unrelated physical column.
    public IEnumerable<QuestRow> PreviousQuests =>
        Source["PreviousQuest"].Elements.Select(v => v.Link).OfType<DefinedValue>().Select(v => new QuestRow(v));
    public IEnumerable<QuestRow> ExcludedQuests => QuestLock.OfType<QuestRow>();
    public IEnumerable<InstanceContentRow> RequiredDuties => InstanceContent.OfType<InstanceContentRow>();
    public IEnumerable<QuestJobGate> JobRequirements
    {
        get
        {
            ClassJobCategoryRow?[] categories = [ClassJobCategory0, ClassJobCategory1];
            foreach (var (category, level) in categories.Zip(ClassJobLevel))
                if (category != null && level > 0) yield return new(category, level);
        }
    }

    public IEnumerable<QuestPayout> ItemRewards
    {
        get
        {
            var mode = RewardMode;
            if (CurrencyRewardCount > 0)
                yield return new(CurrencyReward, DefinedValue.Key(Source[nameof(CurrencyReward)].Raw) ?? 0,
                    CurrencyRewardCount, "currency", 0);
            if (TomestoneCountReward > 0)
            {
                int slot = DefinedValue.Key(TomestoneReward.Raw) ?? 0;
                var stone = Source.Sheet.Source.Game.Tables.In(Source.Sheet.Language).GetTomestones().BySlot(slot);
                yield return new(stone?.Item, slot, TomestoneCountReward, "tomestone", 0);
            }
            foreach (var (i, entry) in Catalysts.Index())
                if (entry.CountCatalyst > 0 && entry.Catalyst is { } catalyst)
                    yield return new(catalyst, catalyst.RowId, entry.CountCatalyst, "catalyst", i);

            foreach (var (i, entry) in Rewards.Index())
            {
                if (DefinedValue.Key(entry.Reward.Raw) is not int raw || raw == 0) continue;
                var link = entry.Reward.Link;
                if (link?.Sheet.Name == "QuestClassJobReward")
                {
                    foreach (var row in link.Subrows.Select(v => new QuestClassJobRewardRow(v)))
                    {
                        if (row.ClassJobCategory is not { } category) continue;
                        foreach (var r in row.Rewards)
                            if (r.Amount > 0 && r.Item is { } item)
                                yield return new(item, raw, r.Amount, "classJob", i, Category: category);
                    }
                }
                else if (link?.Sheet.Name == "BeastRankBonus")
                {
                    var bonus = new BeastRankBonusRow(link);
                    var amounts = bonus.ItemQuantity.ToArray();
                    yield return new(bonus.Item, raw, amounts.DefaultIfEmpty().Max(), "rank", i, AmountsByRank: amounts);
                }
                else
                {
                    var kind = mode == "gender" ? Rules.Lookup("questGenderSlots", i) : mode;
                    var item = link?.Sheet.Name == "Item" ? new ItemRow(link) : null;
                    yield return new(item, raw, entry.ItemCountReward, kind ?? "unknown", i, Stain: RewardStain[i]);
                }
            }
            foreach (var (i, entry) in OptionalItems.Index())
                if (entry.CountReward > 0 && entry.Reward is { } item)
                    yield return new(item, item.RowId, entry.CountReward, mode == "onePerDay" ? mode : "one",
                        i, entry.IsHQReward, entry.StainReward);
        }
    }
}
