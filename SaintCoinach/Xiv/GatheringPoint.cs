#nullable enable
using System.Collections.Generic;
using System.Linq;
using SaintCoinach.Definitions;

namespace SaintCoinach.Xiv;

public sealed partial class GatheringPoint : ILocatable
{
    public Item? FolkloreBook => GatheringSubCategory?.Item;
    public IEnumerable<GatheringPointBonus> Bonuses => GatheringPointBonus.OfType<GatheringPointBonus>();

    public IEnumerable<Item> HiddenItems
    {
        get
        {
            var game = Source.Sheet.Source.Game;
            var language = Source.Sheet.Language;
            var links = game.GetSheet("GatheringItemPoint", language);
            var gathering = game.Tables.In(language).GatheringItem;
            var seen = new HashSet<int>(GatheringPointBase?.Items.Select(i => i.RowId) ?? []);
            foreach (var row in links.LookupAll(RowId, nameof(GatheringItemPoint.GatheringPoint)))
                if (gathering.TryGetRow(row.RowId, out var entry) && entry.Item.Link is { Sheet.Name: "Item" } item &&
                    seen.Add(item.RowId)) yield return new Item(item);
        }
    }

    public IEnumerable<GatheringWindow> Windows
    {
        get
        {
            static int? Minutes(ushort value) => value < 2400 && value % 100 < 60
                ? value / 100 * 60 + value % 100 : null;
            var game = Source.Sheet.Source.Game;
            if (!game.Tables.In(Source.Sheet.Language).GatheringPointTransient.TryGetRow(RowId, out var transient))
                yield break;
            if (Minutes(transient.EphemeralStartTime) is int start &&
                Minutes(transient.EphemeralEndTime) is int end && start != end)
            {
                yield return new(start, (end - start + 1440) % 1440, true, null);
                yield break;
            }
            if (transient.GatheringRarePopTimeTable is not { } table) yield break;
            foreach (var entry in table.Object0)
                if (Minutes(entry.StartTime) is int time)
                    yield return new(time, game.Rules.Id("rareDurationMinutes", entry.Duration), false, entry.Duration);
        }
    }

    public IEnumerable<Level> Locations => Level.ForObject(Source);

    public GatheringPointBase? Base => GatheringPointBase;
}
