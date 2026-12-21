#nullable enable
using System.Collections.Generic;

namespace SaintCoinach.Xiv;

public sealed class ItemComparer : IComparer<Item>
{
    public enum Option { None = 0, Ascending = 1, Descending = -1 }
    #region Properties

    public static ItemComparer Default { get; } = new();
    public Option CategoryOption { get; init; } = Option.Ascending;
    public Option EquipLevelOption { get; init; } = Option.Descending;
    public Option ItemLevelOption { get; init; } = Option.Descending;

    #endregion

    public int Compare(Item? x, Item? y)
    {
        if (ReferenceEquals(x, y)) return 0;
        if (x == null) return -1;
        if (y == null) return 1;
        int result = CompareCategoryMajor(x, y);
        if (result == 0) result = CompareCategoryMinor(x, y);
        if (result == 0) result = CompareEquipLevel(x, y);
        if (result == 0) result = CompareItemLevel(x, y);
        return result == 0 ? x.RowId.CompareTo(y.RowId) : result;
    }

    public int CompareCategoryMajor(Item x, Item y) => (int)CategoryOption *
        (x.ItemUICategory?.OrderMajor ?? 0).CompareTo(y.ItemUICategory?.OrderMajor ?? 0);
    public int CompareCategoryMinor(Item x, Item y) => (int)CategoryOption *
        (x.ItemUICategory?.OrderMinor ?? 0).CompareTo(y.ItemUICategory?.OrderMinor ?? 0);
    public int CompareEquipLevel(Item x, Item y) => (int)EquipLevelOption * Equip(x).CompareTo(Equip(y));
    private static int Equip(Item item) => item.EquipSlotCategory == null ? 0 : item.LevelEquip;
    public int CompareItemLevel(Item x, Item y) => (int)ItemLevelOption *
        (x.LevelItem?.RowId ?? 0).CompareTo(y.LevelItem?.RowId ?? 0);
}
