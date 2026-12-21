#nullable enable
using SaintCoinach.Ex;

namespace SaintCoinach.Xiv;

public interface IItem
{
    #region Properties

    int RowId { get; }
    LocalizedText Name { get; }
    LocalizedText Singular { get; }
    LocalizedText Plural { get; }
    IconReference? Icon { get; }
    uint StackSize { get; }

    #endregion
}
