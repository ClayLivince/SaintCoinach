#nullable enable
using SaintCoinach.Definitions;

namespace SaintCoinach.Xiv;

public interface IClassJobAction
{
    int RowId { get; }
    LocalizedText Name { get; }
    IconReference? Icon { get; }
    LocalizedText? Description { get; }
    ClassJob? ClassJob { get; }
    ClassJobCategory? ClassJobCategory { get; }
    byte ClassJobLevel { get; }
}
