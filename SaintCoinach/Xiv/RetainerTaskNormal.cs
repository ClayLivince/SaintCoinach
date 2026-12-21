#nullable enable
using System.Linq;
using System.Collections.Generic;

namespace SaintCoinach.Xiv;

public sealed partial class RetainerTaskNormal : IItemSource
{
    #region Properties

    public IEnumerable<Item> Items { get { if (Item is { } item) yield return item; } }

    public IEnumerable<int> Quantities => Quantity.Select(value => (int)value);

    #endregion
}
