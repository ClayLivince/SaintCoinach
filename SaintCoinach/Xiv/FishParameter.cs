#nullable enable
using System.Collections.Generic;
using System.Linq;

namespace SaintCoinach.Xiv;

public sealed partial class FishParameter
{
    #region Properties

    public Item? Fish => Item.Link?.AsRow<Item>();
    public EventItem? EventFish => Item.Link?.AsRow<EventItem>();

    #endregion
}
