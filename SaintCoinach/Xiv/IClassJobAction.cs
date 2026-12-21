#nullable enable
using SaintCoinach.Ex;

namespace SaintCoinach.Xiv;

public interface IClassJobAction
{
    #region Properties

    int RowId { get; }
    LocalizedText Name { get; }
    IconReference? Icon { get; }
    LocalizedText? Description { get; }
    ClassJob? ClassJob { get; }
    ClassJobCategory? ClassJobCategory { get; }
    byte ClassJobLevel { get; }

    #endregion
}
