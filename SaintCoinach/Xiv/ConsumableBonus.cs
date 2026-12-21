#nullable enable
using System;
using System.Collections.Generic;

namespace SaintCoinach.Xiv;

/// <summary>Relative values are percentage points. A null limit means uncapped.</summary>
public sealed record ConsumableBonus(BaseParam Parameter, int Value, bool IsRelative, int? Limit)
{
    #region Properties

    public int Amount => Value;
    public int? Maximum => Limit;

    #endregion
}
