#nullable enable
using System;
using System.IO;
using System.Linq;
using System.Threading;
using SC = SaintCoinach.IO;

using System.Runtime.InteropServices;

namespace SaintCoinach.Imaging;

public sealed record Pixels(int Width, int Height, byte[] Bgra, string Info = "")
{
    public Pixels Fit(int bound)
    {
        if (bound <= 0 || Math.Max(Width, Height) <= bound) return this;
        double scale = (double)bound / Math.Max(Width, Height);
        int w = Math.Max(1, (int)Math.Round(Width * scale)), h = Math.Max(1, (int)Math.Round(Height * scale));
        byte[] output = new byte[checked(w * h * 4)];
        var src = MemoryMarshal.Cast<byte, uint>(Bgra);
        var dst = MemoryMarshal.Cast<byte, uint>(output.AsSpan());
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
                dst[y * w + x] = src[(int)((y + .5) * Height / h) * Width + (int)((x + .5) * Width / w)];
        return new(w, h, output, Info);
    }
}

public static class TextureDecoder
{
    // Shared across windows. Waiting jobs do not hold full-sized image buffers.
    static readonly SemaphoreSlim Gate = new(2, 2), Large = new(1, 1);
    // Each BC/DXT block is independent. Decode just the blocks touched by the
    // thumbnail in one batch, preserving the same sample positions as Fit.
    public static Pixels SampleBlocks(byte[] source, ImageFormat format, int width, int height,
        int bound, CancellationToken token)
    {
        double scale = (double)bound / Math.Max(width, height);
        int w = Math.Max(1, (int)Math.Round(width * scale)), h = Math.Max(1, (int)Math.Round(height * scale));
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

    public static Pixels Decode(ImageFile image, int limit, CancellationToken token)
    {
        int w = image.Width, h = image.Height;
        long area = (long)w * h;
        if (w <= 0 || h <= 0 || area > 32L * 1024 * 1024) throw new InvalidDataException($"Texture {w} × {h} exceeds the preview limit. Extract the original file.");
        bool large = area > 1_048_576;
        Gate.Wait(token);
        try
        {
            if (large) Large.Wait(token);
            try
            {
                token.ThrowIfCancellationRequested();
                if (limit is > 0 and <= 256 && Math.Max(w, h) > limit * 4 &&
                    image.Format is ImageFormat.Dxt1 or ImageFormat.Dxt3 or ImageFormat.Dxt5 or ImageFormat.BC4 or ImageFormat.BC5 or ImageFormat.BC7)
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
            finally { if (large) Large.Release(); }
        }
        finally { Gate.Release(); }
    }
    public static ImageFile? Open(SC.File f,string path)
    {
        if(f is ImageFile image)return image;
        if(f is SC.FileDefault data && path.EndsWith(".atex",StringComparison.OrdinalIgnoreCase) &&
            f.CommonHeader.Length is >=80 and <=50331648)return new ImageFile(data);
        return null;
    }
}
