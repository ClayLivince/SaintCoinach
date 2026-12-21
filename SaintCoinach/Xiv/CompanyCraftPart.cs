#nullable enable
using System.Collections.Generic;
using System.Linq;

namespace SaintCoinach.Xiv;

public sealed partial class CompanyCraftPart
{
    #region Properties

    public IEnumerable<CompanyCraftProcess> Processes => CompanyCraftProcess.OfType<CompanyCraftProcess>();

    public IEnumerable<CompanyCraftProcess> CompanyCraftProcesses => Processes;

    #endregion
}
