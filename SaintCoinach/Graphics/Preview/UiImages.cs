#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using SaintCoinach.Imaging;

namespace SaintCoinach.Graphics.Preview;

public static class UiImages
{
    public static UldPage[] FontSheets(string path, byte[] data)
    {
        var font = SaintCoinach.Inspection.FdtFile.Read(data);
        string stem = Path.GetFileNameWithoutExtension(path).ToLowerInvariant();
        string family =
            stem.EndsWith("_lobby") ? "font_lobby"
            : stem.StartsWith("chn") ? "font_chn_"
            : stem.StartsWith("krn") ? "font_krn_"
            : stem.StartsWith("tc") ? "font_tc_"
            : "font";
        var parts = new List<UldSlice>();
        for (int i = 0; i < font.Glyphs.Length; i++)
        {
            var glyph = font.Glyphs[i];
            if (glyph.Width == 0 || glyph.Height == 0)
                continue;
            parts.Add(
                new UldSlice(glyph.TextureIndex, i, glyph.X, glyph.Y, glyph.Width, glyph.Height)
                {
                    Character = glyph.Character.ToString(),
                }
            );
        }
        return parts
            .GroupBy(x => x.Group)
            .OrderBy(g => g.Key)
            .Select(g => new UldPage(g.Key, $"common/font/{family}{g.Key / 4 + 1}.tex", g.ToArray())
            {
                GlyphChannel = (int)(g.Key % 4),
            })
            .ToArray();
    }

    public static Pixels Cursor(ReadOnlySpan<byte> data) =>
        new(64, 64, Inspection.HwcFile.Read(data).Rgba, "HWC");

    public sealed record Icon(ushort Id, int X, int Y, int Width, int Height, ushort Redirect)
    {
        #region Properties

        public ushort UnknownA { get; init; }
        public ushort UnknownE { get; init; }

        #endregion
    }

    public static Dictionary<ushort, Icon> Icons(byte[] data) =>
        Inspection.GfdFile.Read(data).ById();

    public static Icon? Resolve(IReadOnlyDictionary<ushort, Icon> icons, ushort id)
    {
        for (int n = 0; n < icons.Count && id != 0 && icons.TryGetValue(id, out var icon); n++)
        {
            if (icon.Redirect == 0)
                return icon.Width > 0 && icon.Height > 0 ? icon : null;
            id = icon.Redirect;
        }
        return null;
    }

    public static UldPage[] ControllerSheets(byte[] data, IO.PackCollection packs)
    {
        var icons = Icons(data);
        var slices = new List<UldSlice>();
        foreach (var icon in icons.Values)
        {
            // Aliases share a rectangle. Only the owning ID needs a hit target.
            if (icon.Redirect != 0 || icon.Width == 0 || icon.Height == 0 || icon.Id == 0)
                continue;
            slices.Add(new(icon.Id, 1, icon.X, icon.Y, icon.Width, icon.Height));
            slices.Add(
                new(icon.Id, 2, icon.X * 2, icon.Y * 2 + 341, icon.Width * 2, icon.Height * 2)
            );
        }
        var parts = slices.OrderBy(x => (long)x.W * x.H).ToArray();
        string[] types = ["Xinput", "Ps5", "Ps4", "Ps3", "Lys", "obe"];
        return types
            .Select(t => "common/font/fontIcon_" + t + ".tex")
            .Where(path => packs.FileExists(path))
            .Select((path, i) => new UldPage((uint)i + 1, path, parts))
            .ToArray();
    }
}
