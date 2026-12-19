#nullable enable
using System.Collections.Generic;

namespace SaintCoinach.Xiv;

public interface IItemSource
{
    int RowId { get; }
    IEnumerable<Item> Items { get; }
}
