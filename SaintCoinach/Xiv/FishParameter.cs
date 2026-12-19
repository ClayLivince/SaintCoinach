#nullable enable
using System.Collections.Generic;
using System.Linq;
using SaintCoinach.Definitions;

namespace SaintCoinach.Xiv;

public sealed partial class FishParameter
{
    public Item? Fish => Item.Link is { Sheet.Name: "Item" } row ? new Item(row) : null;
    public EventItem? EventFish => Item.Link is { Sheet.Name: "EventItem" } row ? new EventItem(row) : null;
}
