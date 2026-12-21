#nullable enable
using System;
using System.Runtime.CompilerServices;
using SaintCoinach.Imaging;
using SaintCoinach.Inspection;

namespace SaintCoinach.Graphics.Preview;

public sealed record CharacterShaderData(Pixels[] Orb, Pixels[] Normal, uint[] Profiles)
{
    #region Fields

    static readonly ConditionalWeakTable<IO.PackCollection, Lazy<CharacterShaderData?>> cache =
        new();

    #endregion

    internal static CharacterShaderData? Open(IO.PackCollection packs) =>
        cache.GetValue(packs, p => new(() => Load(p))).Value;

    static CharacterShaderData? Load(IO.PackCollection packs)
    {
        Pixels[]? Layers(string name) =>
            TextureDecoder.ReadArray(packs, $"chara/common/texture/{name}_array.tex");
        try
        {
            if (!packs.TryGetFile("common/graphics/chara_shader_param.spm", out var file))
                return null;
            var table = SpmFile.Read(file.GetData());
            uint[] ids =
            [
                0xe8001a59,
                0x8fb53404,
                0xf30d1232,
                0x41338e94,
                0xb1febd21,
                0xb7867d05,
                0x5c30c2fc,
                0x947205d5,
                0x671c995b,
                0xf33ff064,
                0xa46a47bb,
                0xe0d24cb4,
                0x85dc1e5c,
                0x773ad7fb,
                0xa8c99005,
                0xd49d56bd,
            ];
            var data = new uint[256 * 32];
            for (int i = 0; i < table.Columns.Length; i++)
            {
                int slot = Array.IndexOf(ids, table.Columns[i].Id);
                if (slot < 0)
                    continue;
                for (int row = 0; row < Math.Min(224, table.Profiles.Length); row++)
                {
                    uint raw = table.Profiles[row].Values[i];
                    data[(32 + row) * 32 + slot] = slot switch
                    {
                        0 => raw switch
                        {
                            0x8b2653b1 => 1u,
                            0x56f16fcb => 2u,
                            0xec8b7389 => 3u,
                            _ => 0u,
                        },
                        9 or 10 or 11 => BitConverter.SingleToUInt32Bits(
                            BitConverter.UInt32BitsToSingle(raw) * (MathF.PI / 180)
                        ),
                        _ => raw,
                    };
                }
            }
            return Layers("tile_orb") is { } orb && Layers("tile_norm") is { } normal
                ? new(orb, normal, data)
                : null;
        }
        catch (Exception e) when (e is not (OutOfMemoryException or OperationCanceledException))
        {
            System.Diagnostics.Debug.WriteLine(e);
            return null;
        }
    }

    // The client always indexes a pair of half-float rows per dye slot.
    internal static byte[] Expand(byte[] source)
    {
        if (source.Length >= 2048)
            return source;
        int[] to = [0, 1, 2, 7, 4, 5, 6, 3, 8, 9, 10, 25, 28, 29, 30, 31];
        var result = new byte[2048];
        for (int row = 0; row < 32; row++)
        for (int c = 0; c < 16; c++)
            Buffer.BlockCopy(source, (row / 2 * 16 + c) * 2, result, (row * 32 + to[c]) * 2, 2);
        return result;
    }
}
