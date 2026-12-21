#nullable enable
using System.Linq;
using SaintCoinach.Graphics.ShPk;

namespace SaintCoinach.Graphics.Preview;

public readonly record struct MaterialTextureSlot(
    MaterialTextureParameter Sampler,
    string? Name,
    string? RequestedPath,
    string? ResolvedPath
);

public sealed record MaterialBindingInfo(
    MaterialTextureSlot[] Slots,
    MaterialShaderKey[] ShaderKeys,
    MaterialConstant[] Overrides,
    int? VertexProgram,
    int? PixelProgram
)
{
    internal static MaterialBindingInfo Create(
        Material material,
        Dx11ShaderPack? package,
        StudioMaterial.MaterialPass? native
    )
    {
        var textures = package?.Selectors?.Textures;
        var slots = new MaterialTextureSlot[material.TextureParameters.Length];
        foreach (var (index, sampler) in material.TextureParameters.Index())
        {
            int texture = sampler.BoundTexture ?? -1;
            slots[index] = new(
                sampler,
                textures?.FirstOrDefault(resource => resource.Id == sampler.ParameterId).Name,
                material.TexturePaths.ElementAtOrDefault(texture),
                material.TexturesFiles.ElementAtOrDefault(texture)?.Path
            );
        }
        return new(
            slots,
            material.ShaderKeys,
            material.Constants,
            package?.LoadedStageIndex(true, native?.Vertex?.Code),
            package?.LoadedStageIndex(false, native?.Code)
        );
    }
}
