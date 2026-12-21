#nullable enable
using System.Collections.Generic;
using System.Linq;

namespace SaintCoinach.Xiv;

public sealed partial class GatheringPointBase : IItemSource
{
    #region Properties

    public IEnumerable<GatheringSlot> Slots
    {
        get
        {
            var entries = Item;
            var ids = ItemIds;
            for (int index = 0; index < entries.Count; index++)
            {
                var value = entries[index];
                int id = ids[index];
                if (id == 0) continue;
                var link = value.Link;
                var gathering = link?.AsRow<GatheringItem>();
                var spear = link?.AsRow<SpearfishingItem>();
                var target = gathering?.Item.Link;
                var item = target?.AsRow<Item>() ?? spear?.Item;
                var eventItem = target?.AsRow<EventItem>();
                yield return new(index, id, gathering, spear, item, eventItem);
            }
        }
    }

    public IEnumerable<Item> Items => Slots.Select(s => s.Item).OfType<Item>();
    public int MaxStars => Slots.Where(s => s.Item != null).Select(s => (int)s.Stars).DefaultIfEmpty().Max();

    public IEnumerable<SpearfishingNotebook> SpearfishingSpots =>
        GameData.GetSheet<SpearfishingNotebook>()
            .LookupAll(RowId, nameof(SpearfishingNotebook.GatheringPointBase));

    public GatheringType? Type => GatheringType;

    #endregion
}
