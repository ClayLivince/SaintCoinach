#nullable enable
using System.Collections.Generic;

namespace SaintCoinach.Xiv;

public sealed partial class Achievement : IItemSource
{
    public IEnumerable<Item> Items { get { if (Item is { } item) yield return item; } }
}
