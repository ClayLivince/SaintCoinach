#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;

namespace SaintCoinach.Xiv;

public sealed partial class TerritoryType
{
    public IEnumerable<Map> Maps => GameData.GetSheet<Map>()
        .LookupAll(RowId, nameof(Map.TerritoryType));

    public Map? GetRelatedMap(uint index) => Maps.FirstOrDefault(m => m.FloorIndex == index) ?? Map;
    public Weather? Forecast(DateTimeOffset time) => EffectiveWeatherRate?.Forecast(time);
    #region Properties

    public IEnumerable<Weather> PossibleWeathers => EffectiveWeatherRate?.PossibleWeathers ?? [];
    public IEnumerable<WeatherGroup> WeatherGroups
    {
        get
        {
            var tables = GameData.Tables;
            if (WeatherRateId is > 0 and var key &&
                tables.Supports<WeatherGroup>())
                foreach (var row in tables.WeatherGroup.GetOrEmpty(key)) yield return row;
        }
    }

    public WeatherRate? EffectiveWeatherRate =>
        WeatherRate ?? WeatherGroups.FirstOrDefault(g => g.SubId == 0)?.WeatherRate;

    public PlaceName? RegionPlaceName => PlaceNameRegion;
    public PlaceName? ZonePlaceName => PlaceNameZone;

    #endregion
}
