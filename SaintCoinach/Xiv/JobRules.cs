#nullable enable
using System.Collections.Generic;
using System.Linq;
using SaintCoinach.Definitions;

namespace SaintCoinach.Xiv;

public sealed partial class ClassJobCategoryRow
{
    // The translated abbreviation is not necessarily a schema field name.
    public bool? Membership(int jobId)
    {
        var flag = Source.Sheet.Source.Game.Rules.Lookup("jobFlags", jobId);
        if (flag == null || !Source.Sheet.Binding.Fields.ContainsKey(flag)) return null;
        return Source[flag].Raw as bool?;
    }

    public IEnumerable<ClassJobRow> Jobs =>
        Source.Sheet.Source.Game.Tables.In(Source.Sheet.Language).ClassJob.Where(j => Membership(j.RowId) == true);
}

public sealed partial class ClassJobRow
{
    public IconReference? Icon => JobIcon("plain");
    public IconReference? FramedIcon => JobIcon("framed");
    private IconReference? JobIcon(string style) =>
        Source.Sheet.Source.Game.Rules.Id("jobIconOffsets", style) is int offset ? new(offset + RowId) : null;

    public IEnumerable<ClassJobCategoryRow> Categories =>
        Source.Sheet.Source.Game.Tables.In(Source.Sheet.Language).ClassJobCategory.Where(c => c.Membership(RowId) == true);

    public IEnumerable<ActionRow> Actions
    {
        get
        {
            var sheet = Source.Sheet.Source.Game.GetSheet("Action", Source.Sheet.Language);
            var direct = sheet.LookupAll(RowId, nameof(ActionRow.ClassJob));
            var shared = Categories.SelectMany(c => sheet.LookupAll(c.RowId, nameof(ActionRow.ClassJobCategory)));
            return direct.Concat(shared).DistinctBy(v => v.RowId).Select(v => new ActionRow(v));
        }
    }
}
