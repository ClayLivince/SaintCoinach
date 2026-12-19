#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;

namespace SaintCoinach.Xiv;

public sealed partial class InstanceContent_Boss
{
    public IEnumerable<TomestoneReward> TomestoneRewards =>
        Source.Sheet.Source.Game.Tables.In(Source.Sheet.Language).GetTomestones().Rewards(CurrencyA, CurrencyB, CurrencyC);
}
