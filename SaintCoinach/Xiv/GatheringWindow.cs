#nullable enable
using System.Collections.Generic;
using System.Linq;

namespace SaintCoinach.Xiv;

/// <summary>Minutes since midnight in Eorzea time. Unknown durations retain their raw value.</summary>
public sealed record GatheringWindow(int StartMinute, int? DurationMinutes, bool Ephemeral, int? RawDuration);
