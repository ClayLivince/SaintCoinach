#nullable enable
using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using SC = SaintCoinach.IO;

namespace SaintCoinach.Imaging;

public sealed record Pixels(int Width, int Height, byte[] Bgra, string Info = "")
{
    public Pixels Fit(int bound)
    {
        if (bound <= 0 || Math.Max(Width, Height) <= bound)
            return this;
        double scale = (double)bound / Math.Max(Width, Height);
        int w = Math.Max(1, (int)Math.Round(Width * scale)),
            h = Math.Max(1, (int)Math.Round(Height * scale));
        byte[] output = new byte[checked(w * h * 4)];
        var src = MemoryMarshal.Cast<byte, uint>(Bgra);
        var dst = MemoryMarshal.Cast<byte, uint>(output.AsSpan());
        for (int y = 0; y < h; y++)
        for (int x = 0; x < w; x++)
            dst[y * w + x] = src[
                (int)((y + .5) * Height / h) * Width + (int)((x + .5) * Width / w)
            ];
        return new(w, h, output, Info);
    }
}

public static class TextureDecoder
{
    internal static Pixels[]? ReadArray(SC.PackCollection packs, string path)
    {
        if (!packs.TryGetFile(path, out var file) || Open(file, path) is not { } image)
            return null;
        int count = image.Layers(0);
        if (count is < 2 or > 256)
            return null;
        var layers = new Pixels[count];
        for (int index = 0; index < count; index++)
            layers[index] = Subresource(image, 0, index, 256, default);
        return layers;
    }

    #region Fields

    // Shared across windows. Waiting jobs do not hold full-sized image buffers.
    static readonly SemaphoreSlim Gate = new(2, 2),
        Large = new(1, 1);

    #endregion

    // Each BC/DXT block is independent. Decode just the blocks touched by the
    // thumbnail in one batch, preserving the same sample positions as Fit.
    public static Pixels SampleBlocks(
        byte[] source,
        ImageFormat format,
        int width,
        int height,
        int bound,
        CancellationToken token
    )
    {
        double scale = (double)bound / Math.Max(width, height);
        int w = Math.Max(1, (int)Math.Round(width * scale)),
            h = Math.Max(1, (int)Math.Round(height * scale));
        int stride = (width + 3) / 4;
        int size = format is ImageFormat.Dxt1 or ImageFormat.BC4 ? 8 : 16;
        var blocks = new byte[checked(w * h * size)];
        var indices = new int[w * h];
        for (int y = 0; y < h; y++)
        {
            token.ThrowIfCancellationRequested();
            int sy = (int)((y + .5) * height / h);
            for (int x = 0; x < w; x++)
            {
                int sx = (int)((x + .5) * width / w);
                int block = (sy / 4 * stride + sx / 4) * size;
                int i = y * w + x;
                source.AsSpan(block, size).CopyTo(blocks.AsSpan(i * size));
                indices[i] = ((4 * y + sy % 4) * (4 * w) + 4 * x + sx % 4) * 4;
            }
        }
        var decoded = ImageConverter.GetA8R8G8B8(blocks, format, 4 * w, 4 * h);
        var output = new byte[w * h * 4];
        for (int i = 0; i < indices.Length; i++)
            decoded.AsSpan(indices[i], 4).CopyTo(output.AsSpan(i * 4));
        return new(w, h, output, $"{width} × {height}   {format}");
    }

    // Material previews use the authored mip chain. Extraction and thumbnail
    // sampling keep their original top-level pixel contract.
    public static Pixels MaterialMap(ImageFile image, int limit, CancellationToken token)
    {
        if (
            limit <= 0
            || image.Depth != 1
            || image.MipCount <= 1
            || (image.ImageHeader.Attributes & 0x3c00000) != 0x800000
        )
            return Decode(image, limit, token);
        int level = 0,
            w = image.Width,
            h = image.Height;
        while (level + 1 < image.MipCount && Math.Max(w, h) / 2 >= limit)
        {
            w = Math.Max(1, w / 2);
            h = Math.Max(1, h / 2);
            level++;
        }
        if (level > 0)
        {
            try
            {
                var bytes = image.ReadMip(level, token);
                var pixels = ImageConverter.GetA8R8G8B8(bytes, image.Format, w, h);
                return new Pixels(
                    w,
                    h,
                    pixels,
                    $"{image.Width} × {image.Height}   {image.Format}   mip {level}"
                ).Fit(limit);
            }
            catch (Exception e)
                when (e
                        is IOException
                            or InvalidDataException
                            or ArgumentException
                            or NotSupportedException
                ) { }
        }
        return Decode(image, limit, token);
    }

    public static Pixels Subresource(
        ImageFile image,
        int level,
        int layer,
        int limit,
        CancellationToken token
    )
    {
        if ((uint)layer >= image.Layers(level))
            throw new ArgumentOutOfRangeException(nameof(layer));
        if (level == 0 && layer == 0)
            return Decode(image, limit, token);
        int w = Math.Max(1, image.Width >> level),
            h = Math.Max(1, image.Height >> level);
        if (image.Width <= 0 || image.Height <= 0 || (long)w * h > 32L * 1024 * 1024)
            throw new InvalidDataException("Invalid texture dimensions");
        int stride = checked(
            image.Format switch
            {
                ImageFormat.Dxt1 or ImageFormat.BC4 => ((w + 3) / 4) * ((h + 3) / 4) * 8,
                ImageFormat.Dxt3
                or ImageFormat.Dxt5
                or ImageFormat.BC5
                or ImageFormat.BC6H
                or ImageFormat.BC7 => ((w + 3) / 4) * ((h + 3) / 4) * 16,
                ImageFormat.A8 or ImageFormat.L8 or ImageFormat.R8Unorm or ImageFormat.R8Uint => w
                    * h,
                ImageFormat.A4R4G4B4
                or ImageFormat.A1R5G5B5
                or ImageFormat.Rg8Unorm
                or ImageFormat.R16Uint
                or ImageFormat.R16Unorm
                or ImageFormat.R16Float
                or ImageFormat.D16
                or ImageFormat.Shadow16 => w * h * 2,
                ImageFormat.A16R16G16B16Float or ImageFormat.Rg32Float => w * h * 8,
                ImageFormat.A32R32G32B32Float => w * h * 16,
                _ => w * h * 4,
            }
        );
        if (stride <= 0)
            throw new InvalidDataException("Invalid texture pitch");
        Gate.Wait(token);
        try
        {
            byte[] bytes;
            int offset = checked(layer * stride);
            try
            {
                bytes = image.ReadMip(level, token);
            }
            catch (Exception e) when (e is IOException or InvalidDataException or ArgumentException)
            {
                bytes = image.ImageHeader.MipData(image.GetData(), level).ToArray();
            }
            if (offset < 0 || offset > bytes.Length - stride)
                throw new InvalidDataException("Missing texture layer");
            token.ThrowIfCancellationRequested();
            var pixels = ImageConverter.GetA8R8G8B8(
                bytes.AsSpan(offset, stride).ToArray(),
                image.Format,
                w,
                h
            );
            return new Pixels(
                w,
                h,
                pixels,
                $"{w} x {h}   {image.Format}   mip {level}   layer {layer}"
            ).Fit(limit);
        }
        finally
        {
            Gate.Release();
        }
    }

    public static Pixels Decode(ImageFile image, int limit, CancellationToken token)
    {
        int w = image.Width,
            h = image.Height;
        long area = (long)w * h;
        if (w <= 0 || h <= 0 || area > 32L * 1024 * 1024)
            throw new InvalidDataException(
                $"Texture {w} × {h} exceeds the preview limit. Extract the original file."
            );
        bool large = area > 1_048_576;
        Gate.Wait(token);
        try
        {
            if (large)
                Large.Wait(token);
            try
            {
                token.ThrowIfCancellationRequested();
                if (
                    limit is > 0 and <= 256
                    && Math.Max(w, h) > limit * 4
                    && image.Format
                        is ImageFormat.Dxt1
                            or ImageFormat.Dxt3
                            or ImageFormat.Dxt5
                            or ImageFormat.BC4
                            or ImageFormat.BC5
                            or ImageFormat.BC7
                )
                    return SampleBlocks(image.GetData(), image.Format, w, h, limit, token);
                if (limit > 0 && Math.Max(w, h) > limit && image.Format == ImageFormat.A8R8G8B8_2)
                {
                    var source = image.GetData();
                    if (source.LongLength >= area * 4)
                        return new Pixels(w, h, source, $"{w} × {h}   {image.Format}").Fit(limit);
                }
                var bytes = ImageConverter.GetA8R8G8B8(image);
                token.ThrowIfCancellationRequested();
                return new Pixels(w, h, bytes, $"{w} × {h}   {image.Format}").Fit(limit);
            }
            finally
            {
                if (large)
                    Large.Release();
            }
        }
        finally
        {
            Gate.Release();
        }
    }

    public static ImageFile? Open(SC.File f, string path)
    {
        if (f is ImageFile image)
            return image;
        if (
            f is SC.FileDefault data
            && path.EndsWith(".atex", StringComparison.OrdinalIgnoreCase)
            && f.CommonHeader.Length is >= 80 and <= 50331648
        )
            return new ImageFile(data);
        return null;
    }
}
