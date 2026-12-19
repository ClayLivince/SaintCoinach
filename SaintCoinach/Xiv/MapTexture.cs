#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using SaintCoinach.Imaging;

namespace SaintCoinach.Xiv;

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
