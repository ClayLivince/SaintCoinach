#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using SaintCoinach.Definitions;

namespace SaintCoinach.Xiv
{
    internal static class LegacyRules
    {
        internal static readonly XivRules Data = XivRules.Load(
            Environment.GetEnvironmentVariable("SAINTCOINACH_DEFINITIONS") ?? AppContext.BaseDirectory);
    }
}
