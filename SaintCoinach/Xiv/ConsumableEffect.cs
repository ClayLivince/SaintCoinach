#nullable enable
using System;
using System.Collections.Generic;

namespace SaintCoinach.Xiv;

public sealed record ConsumableEffect(bool HighQuality, IReadOnlyList<ConsumableBonus> Bonuses,
    TimeSpan? Duration = null, int? Group = null, ItemFood? Food = null);
