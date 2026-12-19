#nullable enable
using SaintCoinach.Definitions;

namespace SaintCoinach.Xiv;

public sealed partial class CraftAction : IClassJobAction
{
    LocalizedText? IClassJobAction.Description => Description;
}
