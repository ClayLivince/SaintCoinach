#nullable enable
using System.Collections.Generic;
using System.Linq;
using SaintCoinach.Ex;

namespace SaintCoinach.Xiv;

public sealed partial class ClassJob
{
    public IconReference? Icon => JobIcon("plain");
    public IconReference? FramedIcon => JobIcon("framed");
    private IconReference? JobIcon(string style) =>
        GameData.Rules.Id("jobIconOffsets", style) is int offset ? new(offset + RowId) : null;

    #region Properties

    public IEnumerable<ClassJobCategory> Categories =>
        GameData.Tables.ClassJobCategory.Where(c => c.Membership(RowId) == true);

    public IEnumerable<Action> Actions
    {
        get
        {
            var sheet = GameData.GetSheet<Action>();
            var direct = sheet.LookupAll(RowId, nameof(Action.ClassJob));
            var shared = Categories.SelectMany(c => sheet.LookupAll(c.RowId, nameof(Action.ClassJobCategory)));
            return direct.Concat(shared).DistinctBy(v => v.RowId);
        }
    }

    public ClassJob? ParentClassJob => ClassJobParent;
    public Item? StartingWeapon => ItemStartingWeaponMainHand;
    public Item? SoulCrystal => ItemSoulCrystal;

    #endregion
}
