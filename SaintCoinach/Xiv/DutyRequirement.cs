#nullable enable
using System.Collections.Generic;

namespace SaintCoinach.Xiv;

public sealed record DutyRequirement(string? Type, IEnumerable<InstanceContent> InstanceContents);
