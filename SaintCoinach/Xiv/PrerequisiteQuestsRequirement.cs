#nullable enable
using System.Collections.Generic;

namespace SaintCoinach.Xiv;

public sealed record PrerequisiteQuestsRequirement(string? Type, IEnumerable<Quest> Quests)
{
    public IEnumerable<Quest> PreviousQuests => Quests;
}
