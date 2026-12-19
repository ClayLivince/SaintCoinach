#nullable enable
using System.Linq;
using System.Collections.Generic;

namespace SaintCoinach.Xiv;

public sealed partial class MonsterNoteTarget
{
    public IEnumerable<MonsterNoteTarget_PlaceNames> Locations => PlaceNames.Where(p => p.Zone != null || p.Location != null);
}
