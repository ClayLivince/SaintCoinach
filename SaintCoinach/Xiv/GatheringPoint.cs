#nullable enable
using System.Collections.Generic;
using System.Linq;

namespace SaintCoinach.Xiv;

public sealed partial class GatheringPoint : ILocatable
{
    #region Properties

    public Item? FolkloreBook => GatheringSubCategory?.Item;
    public IEnumerable<GatheringPointBonus> Bonuses => GatheringPointBonus.OfType<GatheringPointBonus>();

    public IEnumerable<Item> HiddenItems
    {
        get
        {
            var links = GameData.GetSubrowSheet<GatheringItemPoint>();
            var gathering = GameData.Tables.GatheringItem;
            var seen = new HashSet<int>(GatheringPointBase?.Items.Select(i => i.RowId) ?? []);
            foreach (var row in links.LookupAll(RowId, nameof(GatheringItemPoint.GatheringPoint)))
                if (gathering.TryGetRow(row.RowId, out var entry) && entry.Item.Link?.AsRow<Item>() is { } item &&
                    seen.Add(item.RowId)) yield return item;
        }
    }

    public IEnumerable<GatheringWindow> Windows
    {
        get
        {
            static int? Minutes(ushort value) => value < 2400 && value % 100 < 60
                ? value / 100 * 60 + value % 100 : null;
            if (!GameData.Tables.GatheringPointTransient.TryGetRow(RowId, out var transient))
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
                    yield return new(time, GameData.Rules.Id("rareDurationMinutes", entry.Duration), false, entry.Duration);
        }
    }

    public IEnumerable<Level> Locations => Level.ForObject(Source);

    public GatheringPointBase? Base => GatheringPointBase;

    #endregion
}
