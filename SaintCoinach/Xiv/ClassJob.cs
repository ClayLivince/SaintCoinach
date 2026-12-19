#nullable enable
using System.Collections.Generic;
using System.Linq;
using SaintCoinach.Definitions;

namespace SaintCoinach.Xiv;

public sealed partial class ClassJob
{
    public IconReference? Icon => JobIcon("plain");
    public IconReference? FramedIcon => JobIcon("framed");
    private IconReference? JobIcon(string style) =>
        Source.Sheet.Source.Game.Rules.Id("jobIconOffsets", style) is int offset ? new(offset + RowId) : null;

    public IEnumerable<ClassJobCategory> Categories =>
        Source.Sheet.Source.Game.Tables.In(Source.Sheet.Language).ClassJobCategory.Where(c => c.Membership(RowId) == true);

    public IEnumerable<Action> Actions
    {
        get
        {
            var sheet = Source.Sheet.Source.Game.GetSheet("Action", Source.Sheet.Language);
            var direct = sheet.LookupAll(RowId, nameof(Action.ClassJob));
            var shared = Categories.SelectMany(c => sheet.LookupAll(c.RowId, nameof(Action.ClassJobCategory)));
            return direct.Concat(shared).DistinctBy(v => v.RowId).Select(v => new Action(v));
        }
    }

    public ClassJob? ParentClassJob => ClassJobParent;
    public Item? StartingWeapon => ItemStartingWeaponMainHand;
    public Item? SoulCrystal => ItemSoulCrystal;
}
