#nullable enable
using System.Collections.Generic;

namespace SaintCoinach.Xiv;

public interface ILocatable
{
    IEnumerable<Level> Locations { get; }
}
