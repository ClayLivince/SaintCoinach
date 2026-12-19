#nullable enable
using System.Collections.Generic;
using System.Linq;
using SaintCoinach.Definitions;

namespace SaintCoinach.Xiv;

public sealed partial class Leve : ILocatable, IItemSource
{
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

    public CraftLeve? Delivery
    {
        get
        {
            if (DataId.Link is not { Sheet.Name: "CraftLeve" } link) return null;
            var craft = new CraftLeve(link);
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
}
