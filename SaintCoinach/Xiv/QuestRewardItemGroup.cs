#nullable enable
using System.Collections.Generic;

namespace SaintCoinach.Xiv;

public sealed record QuestRewardItemGroup(string Type, ClassJobCategory? ClassJobCategory,
    IReadOnlyList<QuestPayout> Items);
