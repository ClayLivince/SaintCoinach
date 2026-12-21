#nullable enable
using System.Collections.Generic;
using System.Linq;
using SaintCoinach.Ex;

namespace SaintCoinach.Xiv;

public sealed partial class Leve : ILocatable, IItemSource
{
    #region Properties

    public IconReference? PlateIcon => LeveVfx?.Icon;
    public IconReference? FrameIcon => LeveVfxFrame?.Icon;
    public IEnumerable<Level> Locations
    {
        get
        {
            if (LevelLevemete is { } issuer) yield return issuer;
            if (LevelStart is { } start) yield return start;
        }
    }

    public GrandCompany? Company =>
        LeveAssignmentType is { } type &&
        GameData.Rules.Id("leveCompanies", type.RowId) is int id &&
        GameData.Tables.GrandCompany.TryGetRow(id, out var company)
            ? company : null;

    // Garland estimates gathering XP from the level table only when no fixed reward is present.
    public double? EstimatedExperience
    {
        get
        {
            if (ExpReward > 0) return ExpReward;
            if (LeveAssignmentType is not { } type || GameData.Rules.Lookup("leveExperience", type.RowId) != "gathering" ||
                !GameData.Tables.GatheringExp.TryGetRow(ClassJobLevel, out var level)) return null;
            return (double)ExpFactor * level.Exp;
        }
    }

    public CraftLeve? Delivery
    {
        get
        {
            if (DataId.Link?.AsRow<CraftLeve>() is not { } craft) return null;
            return craft.Leve?.RowId == RowId ? craft : null;
        }
    }

    public IEnumerable<LeveRewardItem_RewardSets> RewardGroups => LeveRewardItem?.Groups ?? [];
    public IEnumerable<Item> Items => RewardGroups.SelectMany(group => group.Items).Select(r => r.Item).OfType<Item>();

    public IconReference? CityStateIcon => IconCityState;
    public Level? LevemeteLevel => LevelLevemete;
    public Level? StartLevel => LevelStart;
    public IconReference? IssuerIcon => IconIssuer;
    public LeveVfx? FrameLeveVfx => LeveVfxFrame;

    #endregion
}
