#nullable enable
using System.Collections.Generic;
using System.Linq;
using SaintCoinach.Definitions;
using SaintCoinach.Ex;

namespace SaintCoinach.Xiv;

public sealed partial class Quest : IItemSource
{
    static bool ISheetType<Quest>.IsEmpty(DefinedValue source)
    {
        if (!source.Sheet.HasField(nameof(Name)) || !source.Sheet.HasField(nameof(Id)))
            return source.Row.IsEmptyPlaceholder();
        return !source.HasText(nameof(Id)) && !source.HasText(nameof(Name));
    }

    // Garland ImportQuestEventIcon: repeatable quests share the second offset.
    public int? EventIconId()
    {
        var type = EventIconType;
        if (type == null)
        {
            var key = EventIconTypeId;
            if (key <= 32) return null;
            var types = GameData.GetSheet<EventIconType>();
            if (!types.TryGetRow(key - 32, out type)) return null;
        }
        int icon = type.NpcIconAvailable?.Id ?? 0;
        return icon <= 0 ? null : icon + (type.RowId == 4 ? 0 : IsRepeatable ? 2 : 1);
    }

    public string? ExpansionCode => Expansion is { } expansion
        ? GameData.Rules.Lookup("expansionCodes", expansion.RowId) : null;

    private XivRules Rules => GameData.Rules;
    public string? RepeatSchedule => IsRepeatable ? Rules.Lookup("questRepeatIntervals", RepeatIntervalType) : null;
    public string? PreviousQuestMode => Rules.Lookup("questPrerequisiteJoins", PreviousQuestJoin);
    public string? RewardMode => Rules.Lookup("questRewardModes", ItemRewardType);
    public ENpcResident? IssuerNpc => Resident(IssuerStart);
    public ENpcResident? TargetNpc => Resident(TargetEnd);
    private static ENpcResident? Resident(DefinedValue value) =>
        value.Link?.AsRow<ENpcResident>();

    #region Properties

    // PreviousQuest[0..] are separated by an unrelated physical column.
    public IEnumerable<Quest> PreviousQuests =>
        new[] { PreviousQuest_0, PreviousQuest_1, PreviousQuest_2 }.OfType<Quest>();
    public IEnumerable<Quest> ExcludedQuests => QuestLock.OfType<Quest>();
    public IEnumerable<InstanceContent> RequiredDuties => InstanceContent.OfType<InstanceContent>();
    public IEnumerable<QuestJobGate> JobRequirements
    {
        get
        {
            ClassJobCategory?[] categories = [ClassJobCategory0, ClassJobCategory1];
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
                yield return new(CurrencyReward, CurrencyRewardId,
                    CurrencyRewardCount, "currency", 0);
            if (TomestoneCountReward > 0)
            {
                int slot = TomestoneRewardId;
                var stone = GameData.Tables.GetTomestones().BySlot(slot);
                yield return new(stone?.Item, slot, TomestoneCountReward, "tomestone", 0);
            }
            foreach (var (i, entry) in Catalysts.Index())
                if (entry.CountCatalyst > 0 && entry.Catalyst is { } catalyst)
                    yield return new(catalyst, catalyst.RowId, entry.CountCatalyst, "catalyst", i);

            foreach (var (i, entry) in Rewards.Index())
            {
                var raw = entry.RewardId;
                if (raw == 0) continue;
                var link = entry.Reward.Link;
                if (link?.AsSubrows<QuestClassJobReward>() is { } rewards)
                {
                    foreach (var row in rewards)
                    {
                        if (row.ClassJobCategory is not { } category) continue;
                        foreach (var r in row.Rewards)
                            if (r.Amount > 0 && r.Item is { } item)
                                yield return new(item, raw, r.Amount, "classJob", i, Category: category) { JobSubId = row.SubId };
                    }
                }
                else if (link?.AsRow<BeastRankBonus>() is { } bonus)
                {
                    var amounts = bonus.ItemQuantity.ToArray();
                    yield return new(bonus.Item, raw, amounts.DefaultIfEmpty().Max(), "rank", i, AmountsByRank: amounts);
                }
                else
                {
                    var kind = mode == "gender" ? Rules.Lookup("questGenderSlots", i) : mode;
                    var item = link?.AsRow<Item>();
                    yield return new(item, raw, entry.ItemCountReward, kind ?? "unknown", i, Stain: RewardStain[i]);
                }
            }
            foreach (var (i, entry) in OptionalItems.Index())
                if (entry.CountReward > 0 && entry.Reward is { } item)
                    yield return new(item, item.RowId, entry.CountReward, mode == "onePerDay" ? mode : "one",
                        i, entry.IsHQReward, entry.StainReward) { IsOptional = true };
        }
    }
    public string? RequiredDutyMode => Rules.Lookup("questPrerequisiteJoins", InstanceContentJoin);
    public IEnumerable<ENpcResident> InvolvedENpcs =>
        new[] { IssuerNpc, TargetNpc }.OfType<ENpcResident>().DistinctBy(n => n.RowId);
    public IEnumerable<Item> Items => ItemRewards.Select(r => r.Item).OfType<Item>();

    public ENpcResident? IssuingENpc => IssuerNpc;
    public ENpcResident? TargetENpc => TargetNpc;
    public string? RepeatInterval => RepeatSchedule;
    public IconReference? SpecialIcon => IconSpecial;
    public uint Gil => GilReward;
    public ClassJob? ClassJob => ClassJobUnlock;
    public Emote? Emote => EmoteReward;
    public Action? Action => ActionReward;
    public byte Reputation => ReputationReward;
    public QuestRewardOther? QuestRewardOther => OtherReward;

    public QuestRequirements Requirements => new(this);
    // Rewards is the generated array of raw slots.
    public QuestRewards RewardDetails => new(this);
    public IEnumerable<QuestRewardItemGroup> RewardGroups => RewardDetails.Items;

    #endregion
}
