#nullable enable
using System;
using System.Collections.Generic;
using SaintCoinach.Definitions;

namespace SaintCoinach.Xiv;

public sealed partial class ItemFood
{
    public IEnumerable<ConsumableBonus> GetBonuses(bool highQuality = false)
    {
        foreach (var bonus in BonusParams)
        {
            if (bonus.BaseParam is not { } parameter) continue;
            var maximum = highQuality ? bonus.MaxHQ : bonus.Max;
            yield return new(parameter, highQuality ? bonus.ValueHQ : bonus.Value,
                bonus.IsRelative, bonus.IsRelative && maximum != 0 ? maximum : null);
        }
    }

    public IEnumerable<ConsumableBonus> Parameters => GetBonuses();
}
