#nullable enable
using System.Collections.Generic;
using System.Linq;
using SaintCoinach.Definitions;

namespace SaintCoinach.Xiv;

public sealed partial class Quest : IItemSource
{
    // Garland ImportQuestEventIcon: repeatable quests share the second offset.
    public static int? EventIconId(DefinedValue quest)
    {
        var field=quest["EventIconType"];
        var type=field.Value as DefinedValue;
        if(type==null)
        {
            int key=System.Convert.ToInt32(field.Raw);
            if(key<=32)return null;
            var types=quest.Sheet.Source.Game.GetSheet("EventIconType",quest.Sheet.Language);
            if(!types.TryGetRow(key-32,out type))return null;
        }
        int icon=System.Convert.ToInt32(type!.Row.GetRaw(0));
        return icon<=0?null:icon+(type.RowId==4?0:System.Convert.ToBoolean(quest["IsRepeatable"].Raw)?2:1);
    }

    public string? ExpansionCode => Expansion is { } expansion
        ? Source.Sheet.Source.Game.Rules.Lookup("expansionCodes", expansion.RowId) : null;

    private XivRules Rules => Source.Sheet.Source.Game.Rules;
    public string? RepeatSchedule => IsRepeatable ? Rules.Lookup("questRepeatIntervals", RepeatIntervalType) : null;
    public string? PreviousQuestMode => Rules.Lookup("questPrerequisiteJoins", PreviousQuestJoin);
    public string? RewardMode => Rules.Lookup("questRewardModes", ItemRewardType);
    public ENpcResident? IssuerNpc => Resident(IssuerStart);
    public ENpcResident? TargetNpc => Resident(TargetEnd);
    private static ENpcResident? Resident(DefinedValue value) =>
        value.Link is { Sheet.Name: "ENpcResident" } npc ? new ENpcResident(npc) : null;

    // PreviousQuest[0..] are separated by an unrelated physical column.
    public IEnumerable<Quest> PreviousQuests =>
        Source["PreviousQuest"].Elements.Select(v => v.Link).OfType<DefinedValue>().Select(v => new Quest(v));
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
                    foreach (var row in link.Subrows.Select(v => new QuestClassJobReward(v)))
                    {
                        if (row.ClassJobCategory is not { } category) continue;
                        foreach (var r in row.Rewards)
                            if (r.Amount > 0 && r.Item is { } item)
                                yield return new(item, raw, r.Amount, "classJob", i, Category: category) { JobSubId = row.SubId };
                    }
                }
                else if (link?.Sheet.Name == "BeastRankBonus")
                {
                    var bonus = new BeastRankBonus(link);
                    var amounts = bonus.ItemQuantity.ToArray();
                    yield return new(bonus.Item, raw, amounts.DefaultIfEmpty().Max(), "rank", i, AmountsByRank: amounts);
                }
                else
                {
                    var kind = mode == "gender" ? Rules.Lookup("questGenderSlots", i) : mode;
                    var item = link?.Sheet.Name == "Item" ? new Item(link) : null;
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
}
