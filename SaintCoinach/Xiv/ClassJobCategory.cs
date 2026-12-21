#nullable enable
using System.Collections.Generic;
using System.Linq;

namespace SaintCoinach.Xiv;

public sealed partial class ClassJobCategory
{
    // The translated abbreviation is not necessarily a schema field name.
    public bool? Membership(int jobId)
    {
        var flag = GameData.Rules.Lookup("jobFlags", jobId);
        if (flag == null || !Source.Sheet.HasField(flag)) return null;
        return Source[flag].Raw as bool?;
    }

    #region Properties

    public IEnumerable<ClassJob> Jobs =>
        GameData.Tables.ClassJob.Where(j => Membership(j.RowId) == true);

    public IEnumerable<ClassJob> ClassJobs => Jobs;

    #endregion
}
