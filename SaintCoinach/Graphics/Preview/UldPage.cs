#nullable enable
using System;
using System.IO;
using System.Linq;
using SaintCoinach.Imaging;
using SaintCoinach.Inspection;

namespace SaintCoinach.Graphics.Preview;

public sealed record UldPage(uint Id, string Path, UldSlice[] Parts)
{
    #region Properties

    public int? GlyphChannel { get; init; }
    public bool PreferHighResolution { get; init; }

    #endregion

    public override string ToString() =>
        $"#{Id}   {Path}   ({Parts.Length})" + (GlyphChannel is int c ? "   " + "RGBA"[c] : "");

    public (Pixels Image, string Path, int Scale, UldSlice[] Parts) LoadTexture(
        IO.PackCollection packs,
        System.Threading.CancellationToken ct
    )
    {
        ct.ThrowIfCancellationRequested();
        ImageFile? standard = packs.TryGetFile(Path, out var file)
            ? TextureDecoder.Open(file, Path)
            : null;
        if (
            (PreferHighResolution || standard == null)
            && Path.EndsWith(".tex", StringComparison.OrdinalIgnoreCase)
            && !Path.EndsWith("_hr1.tex", StringComparison.OrdinalIgnoreCase)
        )
        {
            string highPath = Path[..^4] + "_hr1.tex";
            try
            {
                if (
                    packs.TryGetFile(highPath, out var highFile)
                    && TextureDecoder.Open(highFile, highPath) is { } high
                )
                {
                    // ULD coordinates are in standard pixels. Some clients only ship HR1.
                    int scale = standard == null ? 2 : high.Width / Math.Max(1, standard.Width);
                    if (
                        standard == null
                        || (
                            scale >= 1
                            && high.Width == standard.Width * scale
                            && high.Height == standard.Height * scale
                        )
                    )
                        return DecodeTexture(high, highPath, scale, ct);
                }
            }
            catch (Exception error)
                when (standard != null
                    && error
                        is IOException
                            or InvalidDataException
                            or NotSupportedException
                            or ArgumentException
                )
            {
                // An unreadable optional texture should not hide the regular atlas.
            }
        }
        if (standard == null)
            throw new IOException("Texture unavailable: " + Path);
        return DecodeTexture(standard, Path, 1, ct);
    }

    (Pixels Image, string Path, int Scale, UldSlice[] Parts) DecodeTexture(
        ImageFile tex,
        string path,
        int scale,
        System.Threading.CancellationToken ct
    )
    {
        if ((long)tex.Width * tex.Height > 16777216)
            throw new IOException("Texture exceeds preview limit");
        var slices = Parts
            .Select(s =>
                s with
                {
                    X = s.X * scale,
                    Y = s.Y * scale,
                    W = s.W * scale,
                    H = s.H * scale,
                }
            )
            .ToArray();
        var image = TextureDecoder.Decode(tex, 0, ct);
        if (GlyphChannel is int channel)
        {
            int offset = channel switch
            {
                0 => 2,
                1 => 1,
                2 => 0,
                3 => 3,
                _ => throw new InvalidDataException("Unknown glyph channel"),
            };
            var pixels = new byte[image.Bgra.Length];
            for (int i = 0; i < pixels.Length; i += 4)
            {
                pixels[i] = pixels[i + 1] = pixels[i + 2] = 255;
                pixels[i + 3] = image.Bgra[i + offset];
            }
            image = image with { Bgra = pixels };
        }
        return (image, path, scale, slices);
    }

    public static UldPage[] Read(byte[] b)
    {
        if (AssetData.Identify(b) != AssetKind.Uld || b.Length < 16)
            return [];
        UldFile doc;
        try
        {
            doc = UldFile.Read(b, atlasOnly: true);
        }
        catch (InvalidDataException)
        {
            return [];
        }
        var parts = doc
            .PartLists.SelectMany(g =>
                g.Parts.Select(
                    (part, index) =>
                        (
                            part.Texture,
                            Slice: new UldSlice(
                                g.Id,
                                index,
                                part.X,
                                part.Y,
                                part.Width,
                                part.Height
                            )
                        )
                )
            )
            .Where(x => x.Slice.W > 0 && x.Slice.H > 0)
            .GroupBy(x => x.Texture)
            .ToDictionary(
                g => g.Key,
                g => g.Select(x => x.Slice).OrderBy(x => (long)x.W * x.H).ToArray()
            );
        return doc
            .Textures.Where(t => t.Path.Length > 0 && parts.ContainsKey(t.Id))
            .Select(t => new UldPage(
                t.Id,
                t.Path.Replace('\\', '/').ToLowerInvariant(),
                parts[t.Id]
            ))
            .ToArray();
    }
}

public sealed record UldSlice(uint Group, int Index, int X, int Y, int W, int H)
{
    #region Properties

    public string? Character { get; init; }

    #endregion

    public override string ToString() =>
        (Character == null ? "" : Character + "   ")
        + $"Part {Group}  #{Index}    ({X}, {Y})    {W} × {H}";

    public bool Fits(Pixels p) =>
        X >= 0 && Y >= 0 && W > 0 && H > 0 && X <= p.Width - W && Y <= p.Height - H;

    public Pixels Crop(Pixels p)
    {
        if (!Fits(p))
            throw new InvalidDataException("Slice outside texture");
        var dst = new byte[checked(W * H * 4)];
        for (int y = 0; y < H; y++)
            Buffer.BlockCopy(p.Bgra, ((Y + y) * p.Width + X) * 4, dst, y * W * 4, W * 4);
        return new(W, H, dst);
    }
}
