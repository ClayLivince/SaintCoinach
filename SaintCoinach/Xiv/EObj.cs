#nullable enable
using System.Collections.Generic;

namespace SaintCoinach.Xiv;

public sealed partial class EObj : ILocatable
{
    public IEnumerable<Level> Locations => Level.ForObject(Source);
}
