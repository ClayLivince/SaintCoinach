#nullable enable
using System.Linq;
using System.Collections.Generic;

namespace SaintCoinach.Xiv;

public sealed partial class CompanyCraftDraftCategory
{
    public IEnumerable<CompanyCraftType> CompanyCraftTypes => CompanyCraftType.OfType<CompanyCraftType>();
}
