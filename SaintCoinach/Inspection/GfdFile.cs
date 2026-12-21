#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using Icon = SaintCoinach.Graphics.Preview.UiImages.Icon;

namespace SaintCoinach.Inspection;

public sealed record GfdFile(Icon[] Glyphs)
{
    public static GfdFile Read(ReadOnlyMemory<byte> bytes)
    {
        var reader = new AssetBuffer(bytes);
        if (!bytes.Span.StartsWith("gftd0100"u8) || reader.ReadUInt32(8) > 65536)
            throw new InvalidDataException("Invalid GFD header");
        return new(
            reader.Rows(
                16,
                reader.ReadInt32(8),
                16,
                offset => new Icon(
                    reader.ReadUInt16(offset),
                    reader.ReadUInt16(offset + 2),
                    reader.ReadUInt16(offset + 4),
                    reader.ReadUInt16(offset + 6),
                    reader.ReadUInt16(offset + 8),
                    reader.ReadUInt16(offset + 12)
                )
                {
                    UnknownA = reader.ReadUInt16(offset + 10),
                    UnknownE = reader.ReadUInt16(offset + 14),
                }
            )
        );
    }

    public Dictionary<ushort, Icon> ById()
    {
        var result = new Dictionary<ushort, Icon>();
        foreach (var icon in Glyphs)
            result[icon.Id] = icon;
        return result;
    }
}

public sealed record HwcFile(byte[] Rgba)
{
    public static HwcFile Read(ReadOnlySpan<byte> data)
    {
        if (data.Length != 64 * 64 * 4)
            throw new InvalidDataException("Expected a 64 x 64 hardware cursor.");
        var pixels = new byte[data.Length];
        for (int i = 0; i < data.Length; i += 4)
        {
            data.Slice(i + 1, 3).CopyTo(pixels.AsSpan(i));
            pixels[i + 3] = data[i];
        }
        return new(pixels);
    }
}
