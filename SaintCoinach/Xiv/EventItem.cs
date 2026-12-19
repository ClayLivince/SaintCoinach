#nullable enable

namespace SaintCoinach.Xiv;

public sealed partial class EventItem : IItem
{
    uint IItem.StackSize => StackSize;
}
