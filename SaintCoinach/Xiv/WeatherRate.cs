#nullable enable
using System.Linq;
using System.Collections.Generic;
using System;

namespace SaintCoinach.Xiv;

public sealed partial class WeatherRate
{
    #region Fields

    public static readonly TimeSpan WeatherChangeInterval = TimeSpan.FromHours(8);

    #endregion
    #region Properties

    public IEnumerable<Weather> PossibleWeathers => Weathers.Where(w => w.Rate > 0)
        .Select(w => w.Weather).OfType<Weather>().DistinctBy(w => w.RowId);

    #endregion

    public Weather? Forecast(EorzeaDateTime time) => ForecastUnix(time.GetUnixTime());
    public Weather? Forecast(DateTimeOffset time) => ForecastUnix(time.ToUnixTimeSeconds());

    public Weather? ForecastUnix(long seconds)
    {
        int target = CalculateTarget(seconds);
        foreach (var slot in Weathers)
        {
            if (target < slot.Rate) return slot.Weather;
            target -= slot.Rate;
        }
        return null;
    }

    public static int CalculateTarget(long seconds)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(seconds);
        // Three 8-bell periods per Eorzean day, each lasting 1400 real seconds.
        uint increment = (uint)((seconds / 1400 + 1) % 3 * 8);
        uint seed = unchecked((uint)(seconds / 4200) * 100 + increment);
        uint step = (seed << 11) ^ seed;
        return (int)(((step >> 8) ^ step) % 100);
    }
}
