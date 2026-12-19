#nullable enable
using System.Collections.Generic;
using System.Linq;
using SaintCoinach.Definitions;

namespace SaintCoinach.Xiv;

public sealed partial class ClassJobCategory
{
    // The translated abbreviation is not necessarily a schema field name.
    public bool? Membership(int jobId)
    {
        var flag = Source.Sheet.Source.Game.Rules.Lookup("jobFlags", jobId);
        if (flag == null || !Source.Sheet.Binding.Fields.ContainsKey(flag)) return null;
        return Source[flag].Raw as bool?;
    }

    public IEnumerable<ClassJob> Jobs =>
        Source.Sheet.Source.Game.Tables.In(Source.Sheet.Language).ClassJob.Where(j => Membership(j.RowId) == true);

    public IEnumerable<ClassJob> ClassJobs => Jobs;
}
