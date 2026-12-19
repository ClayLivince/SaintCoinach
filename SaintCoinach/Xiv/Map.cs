#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using SaintCoinach.Definitions;
using SaintCoinach.Imaging;

namespace SaintCoinach.Xiv;

public sealed partial class Map
{
    public MapPosition? FromPixels(double x, double y, bool applyOffset = true)
    {
        if (SizeFactor == 0) return null;
        var scale = 41d / (SizeFactor / 100d) / 2048d;
        return new(1 + (x + (applyOffset ? OffsetX : 0)) * scale,
            1 + (y + (applyOffset ? OffsetY : 0)) * scale);
    }

    public MapPosition? FromWorld(double x, double z)
    {
        var scale = SizeFactor / 100d;
        return FromPixels((x + OffsetX) * scale + 1024, (z + OffsetY) * scale + 1024, false);
    }

    public override string ToString() => Id.ToString();

    public uint? FloorIndex
    {
        get
        {
            string id = Id.ToString();
            int slash = id.LastIndexOf('/');
            return slash >= 0 && uint.TryParse(id.AsSpan(slash + 1), NumberStyles.None,
                CultureInfo.InvariantCulture, out var index) ? index : null;
        }
    }

    public MapTexture? OpenTexture(bool small = false)
    {
        string id = Id.ToString();
        if (string.IsNullOrWhiteSpace(id)) return null;
        string stem = $"ui/map/{id}/{id.Replace("/", "")}";
        string suffix = small ? "_s.tex" : "_m.tex";
        var packs = Source.Sheet.Source.Excel.PackCollection;
        ImageFile? Open(string path) => packs.TryGetFile(path, out var file)
            ? file as ImageFile ?? new ImageFile(file.Pack, file.CommonHeader) : null;
        return Open(stem + suffix) is { } image ? new(image, Open(stem + "m" + suffix)) : null;
    }
    public MapTexture? SmallImage => OpenTexture(small: true);
    public MapTexture? MediumImage => OpenTexture();
    public Graphics.Territory? GetTerritory()
    {
        if (TerritoryType is not { RowId: > 0 } type || !type.Bg.ToString().Contains("/level/")) return null;
        var territory = new Graphics.Territory(type);
        return territory.Terrain == null && territory.LgbFiles.Length == 0 ? null : territory;
    }

    public sbyte Index => MapIndex;
    public PlaceName? RegionPlaceName => PlaceNameRegion;
    public PlaceName? LocationPlaceName => PlaceNameSub;
    public int Hierarchy => DefinedValue.Key(Source[nameof(MapType)].Raw) ?? 0;
}
