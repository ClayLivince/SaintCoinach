#nullable enable
using SaintCoinach.Definitions;

namespace SaintCoinach.Xiv;

public interface IItem
{
    int RowId { get; }
    LocalizedText Name { get; }
    LocalizedText Singular { get; }
    LocalizedText Plural { get; }
    IconReference? Icon { get; }
    uint StackSize { get; }
}
