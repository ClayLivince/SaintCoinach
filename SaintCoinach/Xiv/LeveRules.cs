#nullable enable
using System.Collections.Generic;
using System.Linq;
using SaintCoinach.Definitions;

namespace SaintCoinach.Xiv;

public sealed partial class LeveRow
{
    public IconReference? PlateIcon => LeveVfx?.Icon;
    public IconReference? FrameIcon => LeveVfxFrame?.Icon;
    public IEnumerable<LevelRow> Locations
    {
        get
        {
            if (LevelLevemete is { } issuer) yield return issuer;
            if (LevelStart is { } start) yield return start;
        }
    }

    public GrandCompanyRow? Company =>
        LeveAssignmentType is { } type &&
        Source.Sheet.Source.Game.Rules.Id("leveCompanies", type.RowId) is int id &&
        Source.Sheet.Source.Game.Tables.In(Source.Sheet.Language).GrandCompany.TryGetRow(id, out var company)
            ? company : null;

    // Garland estimates gathering XP from the level table only when no fixed reward is present.
    public double? EstimatedExperience
    {
        get
        {
            if (ExpReward > 0) return ExpReward;
            var game = Source.Sheet.Source.Game;
            if (LeveAssignmentType is not { } type || game.Rules.Lookup("leveExperience", type.RowId) != "gathering" ||
                !game.Tables.In(Source.Sheet.Language).GatheringExp.TryGetRow(ClassJobLevel, out var level)) return null;
            return (double)ExpFactor * level.Exp;
        }
    }

    public CraftLeveRow? Delivery
    {
        get
        {
            if (DataId.Link is not { Sheet.Name: "CraftLeve" } link) return null;
            var craft = new CraftLeveRow(link);
            return craft.Leve?.RowId == RowId ? craft : null;
        }
    }

    public IEnumerable<LeveRewardItemRow_RewardSets> RewardGroups => LeveRewardItem?.Groups ?? [];
}

public sealed partial class CraftLeveRow
{
    public IEnumerable<CraftLeveRow_Items> Deliveries => Items.Where(i => i.Count > 0 && i.Item != null);
}

public sealed partial class LeveRewardItemRow
{
    public IEnumerable<LeveRewardItemRow_RewardSets> Groups =>
        RewardSets.Where(r => r.ProbabilityPercent > 0 && r.LeveRewardItemGroup != null);
}

public sealed partial class LeveRewardItemRow_RewardSets
{
    public double Probability => ProbabilityPercent / 100d;
    public IEnumerable<LeveRewardItemGroupRow_Rewards> Items => LeveRewardItemGroup?.Items ?? [];

    // Equal weights within a group are an export assumption. Do not normalize partial reward tables.
    public double? EstimatedItemProbability => Items.Count() is > 0 and var count ? Probability / count : null;
}

public sealed partial class LeveRewardItemGroupRow
{
    public IEnumerable<LeveRewardItemGroupRow_Rewards> Items => Rewards.Where(r => r.Count > 0 && r.Item != null);
}
