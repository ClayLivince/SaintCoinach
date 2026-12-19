#nullable enable
using SaintCoinach.Definitions;
using System;
using System.Collections.Generic;
using System.Linq;

namespace SaintCoinach.Xiv;

public sealed partial class TerritoryType
{
    public IEnumerable<Map> Maps => Source.Sheet.Source.Game.GetSheet("Map", Source.Sheet.Language)
        .LookupAll(RowId, nameof(Map.TerritoryType)).Select(v => new Map(v));

    public Map? GetRelatedMap(uint index) => Maps.FirstOrDefault(m => m.FloorIndex == index) ?? Map;
    public Weather? Forecast(DateTimeOffset time) => EffectiveWeatherRate?.Forecast(time);
    public IEnumerable<Weather> PossibleWeathers => EffectiveWeatherRate?.PossibleWeathers ?? [];
    public IEnumerable<WeatherGroup> WeatherGroups
    {
        get
        {
            var tables = Source.Sheet.Source.Game.Tables.In(Source.Sheet.Language);
            if (DefinedValue.Key(Source[nameof(WeatherRate)].Raw) is > 0 and int key &&
                tables.Supports(nameof(WeatherGroup)))
                foreach (var row in tables.WeatherGroup.GetOrEmpty(key)) yield return row;
        }
    }

    public WeatherRate? EffectiveWeatherRate =>
        WeatherRate ?? WeatherGroups.FirstOrDefault(g => g.SubId == 0)?.WeatherRate;

    public PlaceName? RegionPlaceName => PlaceNameRegion;
    public PlaceName? ZonePlaceName => PlaceNameZone;
}
