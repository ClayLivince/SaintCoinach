#nullable enable
using System.Collections.Generic;
using System.Linq;

namespace SaintCoinach.Xiv;

public sealed record QuestJobGate(ClassJobCategory Category, ushort Level)
{
    public ClassJobCategory ClassJobCategory => Category;
}
