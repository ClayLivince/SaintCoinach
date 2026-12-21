#nullable enable
using System;
using System.Text;
using SaintCoinach.Imaging;
using SC = SaintCoinach.IO;

namespace SaintCoinach.Inspection;

/// <summary>Suggests an extension without decoding the whole SqPack entry.</summary>
public static class AssetFormat
{
    // Legacy PAP stores its Havok signature at offset 32.
    const int PrefixLength = 42;

    public static string? InferExtension(SC.File file) =>
        file switch
        {
            Graphics.ModelFile => ".mdl",
            ImageFile => ".tex",
            SC.FileDefault binary => InferExtension(binary.ReadPrefix(PrefixLength)),
            _ => null,
        };

    public static string? InferExtension(ReadOnlySpan<byte> prefix)
    {
        if (prefix.Length < 4)
            return null;
        switch (AssetData.Identify(prefix))
        {
            case AssetKind.Pap:
                return ".pap";
            case AssetKind.Avfx:
                return ".avfx";
            case AssetKind.Scd:
                return ".scd";
            case AssetKind.Uld:
                return ".uld";
        }
        if (prefix.StartsWith("\u001bLua"u8))
            return ".luab";
        if (prefix[0] == 0x89 && prefix[1..].StartsWith("PNG\r\n\u001a\n"u8))
            return ".png";
        if (prefix.StartsWith("RIFF"u8) && prefix.Length >= 12 && prefix[8..].StartsWith("WAVE"u8))
            return ".wav";
        return Encoding.ASCII.GetString(prefix[..4]) switch
        {
            "EXHF" => ".exh",
            "EXDF" => ".exd",
            "EXLT" => ".exl",
            "LGB1" => ".lgb",
            "SGB1" => ".sgb",
            "LVB1" => ".lvb",
            "LCB1" => ".lcb",
            "SVB1" => ".svb",
            "UWB1" => ".uwb",
            "ENVB" => ".envb",
            "ESSB" => ".essb",
            "OBSB" => ".obsb",
            "CUTB" => ".cutb",
            "TMLB" => ".tmb",
            "blks" => ".sklb",
            "die\0" => ".eid",
            "ShPk" => ".shpk",
            "ShCd" => ".shcd",
            "fcsv" => ".fdt",
            "gftd" => ".gfd",
            "tlm\0" => ".mlt",
            "twa\0" => ".awt",
            "tea\0" => ".aet",
            "dzg\0" => ".gzd",
            " dgg" => ".ggd",
            "DDS " => ".dds",
            "OggS" => ".ogg",
            _ => null,
        };
    }
}
