#nullable enable
using System;
using System.Collections.Generic;

namespace SaintCoinach.Xiv;

public sealed record VentureTier(int Index, byte? Quantity, VentureStat? Stat, int? Minimum);
