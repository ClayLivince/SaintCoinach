#nullable enable
using System;
using System.Runtime.CompilerServices;
using SaintCoinach.Imaging;
using SaintCoinach.IO;

namespace SaintCoinach.Graphics.Preview;

// g_DetailID indexes the same layer in both engine-provided texture arrays.
public sealed record BackgroundShaderData(Pixels[] Normal, Pixels[] Color)
{
    #region Fields

    private static readonly ConditionalWeakTable<
        PackCollection,
        Lazy<BackgroundShaderData?>
    > cache = new();

    private static readonly ConditionalWeakTable<PackCollection, Lazy<Pixels[]?>> sphereMaps =
        new();

    #endregion

    internal static Pixels[]? SphereMaps(PackCollection packs) =>
        sphereMaps
            .GetValue(
                packs,
                static source =>
                    new(() =>
                        TextureDecoder.ReadArray(source, "bgcommon/texture/sphere_d_array.tex")
                    )
            )
            .Value;

    internal static BackgroundShaderData? Open(PackCollection packs) =>
        cache.GetValue(packs, static source => new(() => Load(source))).Value;

    private static BackgroundShaderData? Load(PackCollection packs)
    {
        const string folder = "bgcommon/nature/detail/texture/";
        try
        {
            if (
                TextureDecoder.ReadArray(packs, folder + "detail_n_array.tex") is not { } normals
                || TextureDecoder.ReadArray(packs, folder + "detail_d_array.tex") is not { } colors
                || normals.Length != colors.Length
            )
                return null;
            return new(normals, colors);
        }
        catch (Exception error)
            when (error is not (OutOfMemoryException or OperationCanceledException))
        {
            System.Diagnostics.Debug.WriteLine(error);
            return null;
        }
    }
}
