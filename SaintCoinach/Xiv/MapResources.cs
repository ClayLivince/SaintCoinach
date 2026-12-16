#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using SaintCoinach.Imaging;

namespace SaintCoinach.Xiv;

public sealed record MapPixels(int Width, int Height, byte[] Bgra);
public sealed record MapTexture(ImageFile Image, ImageFile? Mask)
{
    public MapPixels Decode(bool applyMask = true)
    {
        var pixels = ImageConverter.GetA8R8G8B8(Image);
        if (applyMask && Mask != null)
        {
            if (Image.Width != Mask.Width || Image.Height != Mask.Height)
                throw new InvalidDataException("Map and mask dimensions differ.");
            var overlay = ImageConverter.GetA8R8G8B8(Mask);
            for (int i = 0; i < pixels.Length; i += 4)
            {
                if (overlay[i + 3] == 0) continue;
                for (int c = i; c < i + 3; c++)
                    pixels[c] = (byte)(pixels[c] * overlay[c] / 255);
            }
        }
        return new(Image.Width, Image.Height, pixels);
    }
}

public sealed partial class MapRow
{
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
}

public sealed partial class TerritoryTypeRow
{
    public IEnumerable<MapRow> Maps => Source.Sheet.Source.Game.GetSheet("Map", Source.Sheet.Language)
        .LookupAll(RowId, nameof(MapRow.TerritoryType)).Select(v => new MapRow(v));

    public MapRow? GetRelatedMap(uint index) => Maps.FirstOrDefault(m => m.FloorIndex == index) ?? Map;
}
