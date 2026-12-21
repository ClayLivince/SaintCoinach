#nullable enable
using SaintCoinach.Ex;

namespace SaintCoinach.Xiv;

public sealed partial class CraftAction : IClassJobAction
{
    LocalizedText? IClassJobAction.Description => Description;
}
