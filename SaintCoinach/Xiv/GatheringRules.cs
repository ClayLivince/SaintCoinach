#nullable enable
using System.Collections.Generic;
using System.Linq;
using SaintCoinach.Definitions;

namespace SaintCoinach.Xiv;

public sealed record GatheringSlot(int Index, int SourceId, GatheringItemRow? Gathering,
    SpearfishingItemRow? Spearfishing, ItemRow? Item, EventItemRow? EventItem)
{
    public GatheringItemLevelConvertTableRow? Level => Gathering?.GatheringItemLevel ?? Spearfishing?.GatheringItemLevel;
    public byte Stars => Level?.Stars ?? 0;
}

public sealed partial class GatheringPointBaseRow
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
                var gathering = link?.Sheet.Name == "GatheringItem" ? new GatheringItemRow(link) : null;
                var spear = link?.Sheet.Name == "SpearfishingItem" ? new SpearfishingItemRow(link) : null;
                var target = gathering?.Item.Link;
                var item = target?.Sheet.Name == "Item" ? new ItemRow(target) : spear?.Item;
                var eventItem = target?.Sheet.Name == "EventItem" ? new EventItemRow(target) : null;
                yield return new(index, id, gathering, spear, item, eventItem);
            }
        }
    }

    public IEnumerable<ItemRow> Items => Slots.Select(s => s.Item).OfType<ItemRow>();
    public int MaxStars => Slots.Where(s => s.Item != null).Select(s => (int)s.Stars).DefaultIfEmpty().Max();

    public IEnumerable<SpearfishingNotebookRow> SpearfishingSpots =>
        Source.Sheet.Source.Game.GetSheet("SpearfishingNotebook", Source.Sheet.Language)
            .LookupAll(RowId, nameof(SpearfishingNotebookRow.GatheringPointBase))
            .Select(v => new SpearfishingNotebookRow(v));
}

/// <summary>Minutes since midnight in Eorzea time. Unknown durations retain their raw value.</summary>
public sealed record GatheringWindow(int StartMinute, int? DurationMinutes, bool Ephemeral, int? RawDuration);

public sealed partial class GatheringPointRow
{
    public ItemRow? FolkloreBook => GatheringSubCategory?.Item;
    public IEnumerable<GatheringPointBonusRow> Bonuses => GatheringPointBonus.OfType<GatheringPointBonusRow>();

    public IEnumerable<ItemRow> HiddenItems
    {
        get
        {
            var game = Source.Sheet.Source.Game;
            var language = Source.Sheet.Language;
            var links = game.GetSheet("GatheringItemPoint", language);
            var gathering = game.Tables.In(language).GatheringItem;
            var seen = new HashSet<int>(GatheringPointBase?.Items.Select(i => i.RowId) ?? []);
            foreach (var row in links.LookupAll(RowId, nameof(GatheringItemPointRow.GatheringPoint)))
                if (gathering.TryGetRow(row.RowId, out var entry) && entry.Item.Link is { Sheet.Name: "Item" } item &&
                    seen.Add(item.RowId)) yield return new ItemRow(item);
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

    public IEnumerable<LevelRow> Locations => LevelRow.ForObject(Source);
}

public readonly record struct MapPosition(double X, double Y);

public sealed partial class MapRow
{
    public MapPosition? FromPixels(double x, double y, bool applyOffset = true)
    {
        if (SizeFactor == 0) return null;
        var scale = 41d / (SizeFactor / 100d) / 2048d;
        return new(1 + (x + (applyOffset ? OffsetX : 0)) * scale,
            1 + (y + (applyOffset ? OffsetY : 0)) * scale);
    }

    public MapPosition? FromWorld(double x, double z)
    {
        var scale = SizeFactor / 100d;
        return FromPixels((x + OffsetX) * scale + 1024, (z + OffsetY) * scale + 1024, false);
    }
}

public sealed partial class LevelRow
{
    internal static IEnumerable<LevelRow> ForObject(DefinedValue source)
    {
        var levels = source.Sheet.Source.Game.GetSheet("Level", source.Sheet.Language);
        foreach (var level in levels.LookupAll(source.RowId, nameof(Object)))
            if (level[nameof(Object)].Link?.Sheet.Name == source.Sheet.Name)
                yield return new LevelRow(level);
    }

    public MapPosition? Position => Map?.FromWorld(X, Z);
}

public sealed partial class FishingSpotRow
{
    public IEnumerable<ItemRow> Items => Item.OfType<ItemRow>();
    public MapPosition? Position => X == 0 && Z == 0 ? null : TerritoryType?.Map?.FromPixels(X, Z);
}

public sealed partial class SpearfishingNotebookRow
{
    public MapPosition? Position => X == 0 && Y == 0 ? null : TerritoryType?.Map?.FromPixels(X, Y, false);
}

public sealed partial class FishParameterRow
{
    public ItemRow? Fish => Item.Link is { Sheet.Name: "Item" } row ? new ItemRow(row) : null;
    public EventItemRow? EventFish => Item.Link is { Sheet.Name: "EventItem" } row ? new EventItemRow(row) : null;
}
