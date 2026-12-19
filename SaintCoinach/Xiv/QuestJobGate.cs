#nullable enable
using System.Collections.Generic;
using System.Linq;
using SaintCoinach.Definitions;

namespace SaintCoinach.Xiv;

public sealed record QuestJobGate(ClassJobCategory Category, ushort Level)
{
    public ClassJobCategory ClassJobCategory => Category;
}
