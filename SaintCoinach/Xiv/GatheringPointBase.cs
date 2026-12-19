#nullable enable
using System.Collections.Generic;
using System.Linq;
using SaintCoinach.Definitions;

namespace SaintCoinach.Xiv;

public sealed partial class GatheringPointBase : IItemSource
{
    public IEnumerable<GatheringSlot> Slots
    {
        get
        {
            var entries = Item;
            for (int index = 0; index < entries.Count; index++)
            {
                var value = entries[index];
                if (DefinedValue.Key(value.Raw) is not int id || id == 0) continue;
                var link = value.Link;
                var gathering = link?.Sheet.Name == "GatheringItem" ? new GatheringItem(link) : null;
                var spear = link?.Sheet.Name == "SpearfishingItem" ? new SpearfishingItem(link) : null;
                var target = gathering?.Item.Link;
                var item = target?.Sheet.Name == "Item" ? new Item(target) : spear?.Item;
                var eventItem = target?.Sheet.Name == "EventItem" ? new EventItem(target) : null;
                yield return new(index, id, gathering, spear, item, eventItem);
            }
        }
    }

    public IEnumerable<Item> Items => Slots.Select(s => s.Item).OfType<Item>();
    public int MaxStars => Slots.Where(s => s.Item != null).Select(s => (int)s.Stars).DefaultIfEmpty().Max();

    public IEnumerable<SpearfishingNotebook> SpearfishingSpots =>
        Source.Sheet.Source.Game.GetSheet("SpearfishingNotebook", Source.Sheet.Language)
            .LookupAll(RowId, nameof(SpearfishingNotebook.GatheringPointBase))
            .Select(v => new SpearfishingNotebook(v));

    public GatheringType? Type => GatheringType;
}
