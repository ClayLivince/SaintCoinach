#nullable enable
using System.Collections.Generic;

namespace SaintCoinach.Xiv;

public interface IItemSource
{
    #region Properties

    int RowId { get; }
    IEnumerable<Item> Items { get; }

    #endregion
}
