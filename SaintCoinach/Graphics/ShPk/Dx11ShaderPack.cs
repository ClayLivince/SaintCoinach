#nullable enable
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using SaintCoinach.Inspection;

namespace SaintCoinach.Graphics.ShPk;

// DX11 resource layouts are separate from the older DX9 ShPkHeader.
// Retain the local package once. Stage bytecode and resource layouts are materialized on demand.
public sealed class Dx11ShaderPack
{
    static readonly ConditionalWeakTable<
        IO.PackCollection,
        ConcurrentDictionary<string, Lazy<Dx11ShaderPack?>>
    > Packs = new();

    public sealed record Stage(
        byte[] Code,
        Inspection.PackageResource[] Buffers,
        Inspection.PackageResource[] Samplers,
        Inspection.PackageResource[] Textures
    );

    readonly Dictionary<(bool Vertex, int Index), Lazy<Stage?>> stages = new();

    public Stage? GetStage(bool vertex, int index) =>
        stages.GetValueOrDefault((vertex, index))?.Value;

    public Inspection.ShaderSelectors? Selectors => selectors;

    // Only look at programs already materialized by selection. Inspecting a material
    // should never decode every permutation of a large package.
    internal int? LoadedStageIndex(bool vertex, byte[]? code)
    {
        if (code != null)
            foreach (var (key, stage) in stages)
                if (key.Vertex == vertex && stage.IsValueCreated && stage.Value?.Code == code)
                    return key.Index;
        return null;
    }

    #region Fields

    readonly Dictionary<uint, float[]> defaults = new();
    readonly Dictionary<uint, (int Offset, int Length)> slots = new();
    readonly byte[] initial;
    readonly Inspection.ShaderSelectors? selectors;

    #endregion

    public sealed record Pair(Inspection.PackagePass Pass, Stage Vertex, Stage Pixel);

    public Pair? Link(Inspection.PackagePass pass)
    {
        if (pass.Vertex >= VertexCount || pass.Pixel >= PixelCount)
            return null;
        return
            GetStage(true, (int)pass.Vertex) is { } vs && GetStage(false, (int)pass.Pixel) is { } ps
            ? new(pass, vs, ps)
            : null;
    }

    // AVFX supplies scene selectors directly. This variant uses one color UV
    // and no lighting, palette, distortion or depth-dependent soft particles.
    static uint ShaderKey(string name)
    {
        uint h = 0;
        foreach (char c in name)
        {
            h ^= c;
            for (int i = 0; i < 8; i++)
                h = (h >> 1) ^ ((h & 1) != 0 ? 0xedb88320u : 0u);
        }
        return h;
    }

    static readonly Dictionary<uint, uint> ParticleKeys = new[]
    {
        ("UvSetCount", "1"),
        ("ComputeFinalColorType", "NoneControl"),
        ("DepthOffsetType", "Legacy"),
        ("TextureColor1", "Enable"),
        ("TextureColor1_ColorToAlpha", "Off"),
        ("TextureColor2", "Disable"),
        ("TextureColor3", "Disable"),
        ("TextureColor4", "Disable"),
        ("TextureNormal", "Disable"),
        ("TextureDistortion", "Disable"),
        ("TexturePalette", "Disable"),
        ("TextureReflection", "Disable"),
    }.ToDictionary(x => ShaderKey(x.Item1 + "_Table"), x => ShaderKey(x.Item1 + "_" + x.Item2));

    static readonly AvfxTag[] ParticleTextureRoles =
    [
        AvfxTag.ColorTexture1,
        AvfxTag.ColorTexture2,
        AvfxTag.ColorTexture3,
        AvfxTag.ColorTexture4,
        AvfxTag.NormalTexture,
        AvfxTag.DistortionTexture,
        AvfxTag.PaletteTexture,
        AvfxTag.ReflectionTexture,
    ];
    static readonly string[] ParticleColorOperations = ["Mul", "Add", "Sub", "Max", "Min", "None"];
    static readonly string[] ParticleAlphaOperations = ["Mul", "Max", "Min", "None"];

    public Stage? ParticleColor(
        Inspection.AvfxBlendMode mode = Inspection.AvfxBlendMode.Alpha,
        AvfxBlock? particle = null
    )
    {
        if (selectors == null)
            return null;
        var keys = new Dictionary<uint, uint>(ParticleKeys)
        {
            [ShaderKey("ComputeFinalColorType_Table")] = ShaderKey(
                mode switch
                {
                    Inspection.AvfxBlendMode.Multiply => "ComputeFinalColorType_LerpWhite",
                    Inspection.AvfxBlendMode.Screen => "ComputeFinalColorType_ModulateAlpha",
                    _ => "ComputeFinalColorType_NoneControl",
                }
            ),
            [ShaderKey("TextureColor1_UvNo_Table")] = ShaderKey("TextureColor1_Uv_0"),
        };
        if (particle != null)
        {
            void SetKey(string name, string choice) =>
                keys[ShaderKey(name + "_Table")] = ShaderKey(name + "_" + choice);
            SetKey("UvSetCount", Math.Clamp(particle.Int(AvfxTag.UvSetCount), 0, 4).ToString());
            foreach (var role in ParticleTextureRoles)
            {
                var slot = particle.Get(role);
                if (
                    slot == null
                    || slot.Int(AvfxTag.Enabled) == 0
                    || (slot.FirstTextureIndex is not < 255 && slot.TextureIndex < 0)
                )
                    continue;
                var name = role switch
                {
                    AvfxTag.NormalTexture => "TextureNormal",
                    AvfxTag.DistortionTexture => "TextureDistortion",
                    AvfxTag.PaletteTexture => "TexturePalette",
                    AvfxTag.ReflectionTexture => "TextureReflection",
                    AvfxTag.ColorTexture1 => "TextureColor1",
                    AvfxTag.ColorTexture2 => "TextureColor2",
                    AvfxTag.ColorTexture3 => "TextureColor3",
                    _ => "TextureColor4",
                };
                SetKey(name, "Enable");
                if (role != AvfxTag.PaletteTexture)
                    keys[ShaderKey(name + "_UvNo_Table")] = ShaderKey(
                        name + "_Uv_" + Math.Clamp(slot.Int(AvfxTag.UvSetIndex), 0, 3)
                    );
                bool secondary =
                    role is AvfxTag.ColorTexture2 or AvfxTag.ColorTexture3 or AvfxTag.ColorTexture4;
                // Color-to-alpha is already baked into the decoded preview texture.
                if (secondary || role == AvfxTag.ColorTexture1)
                    SetKey(name + "_ColorToAlpha", "Off");
                if (secondary || role == AvfxTag.ReflectionTexture)
                    SetKey(
                        name + "_CalculateColor",
                        ParticleColorOperations.ElementAtOrDefault(
                            slot.Int(AvfxTag.TextureCalculateColor)
                        ) ?? "Mul"
                    );
                if (secondary)
                    SetKey(
                        name + "_CalculateAlpha",
                        ParticleAlphaOperations.ElementAtOrDefault(
                            slot.Int(AvfxTag.TextureCalculateAlpha)
                        ) ?? "Mul"
                    );
                if (role == AvfxTag.DistortionTexture)
                {
                    AvfxTag[] targets =
                    [
                        AvfxTag.DistortUv1,
                        AvfxTag.DistortUv2,
                        AvfxTag.DistortUv3,
                        AvfxTag.DistortUv4,
                    ];
                    for (int index = 0; index < targets.Length; index++)
                        keys[ShaderKey($"TextureDistortion_UvSet{index}_Table")] = ShaderKey(
                            slot.Int(targets[index]) == 0
                                ? "TextureDistortion_UvSet_Disable"
                                : "TextureDistortion_UvSet_Enable"
                        );
                }
            }
        }
        var node = selectors.Resolve(new Dictionary<uint, uint>(), keys, selectors.Subview);
        return node?.Passes.FirstOrDefault(p => p.Id == 0xc5a5389c) is { Id: 0xc5a5389c } pass
            ? Link(pass)?.Pixel
            : null;
    }

    internal Pair? VerticalFog(Inspection.PackagePass[] passes)
    {
        const uint transparentPass = 0x24CDF1EA;
        foreach (var pass in passes)
        {
            if (pass.Id != transparentPass || Link(pass) is not { } pair)
                continue;
            // Only the untextured depth/sky/LUT variant has this register layout.
            static bool Matches(Inspection.PackageResource[] resources, params string[] names) =>
                resources.Length == names.Length
                && resources.All(binding =>
                    (uint)binding.Slot < names.Length && binding.Name == names[binding.Slot]
                );
            if (
                pair.Vertex.Textures.Length == 0
                && Matches(
                    pair.Vertex.Buffers,
                    "g_MaterialParameter",
                    "g_CameraParameter",
                    "g_Parameter",
                    "g_InstanceParameter"
                )
                && Matches(
                    pair.Pixel.Buffers,
                    "g_MaterialParameter",
                    "g_CommonParameter",
                    "g_CameraParameter",
                    "g_FogParameter",
                    "g_Parameter"
                )
                && Matches(
                    pair.Pixel.Textures,
                    "g_SamplerDepth",
                    "g_SkySampler",
                    "g_FogWeightLutSampler"
                )
            )
                return pair;
        }
        return null;
    }

    public Pair? Cloud(bool band)
    {
        if (selectors == null)
            return null;
        Dictionary<uint, uint> empty = [];
        var node = selectors.Resolve(
            empty,
            empty,
            selectors.Subview,
            band ? 0xa2f76b97u : 0xd9d58038u
        );
        return node?.Passes.FirstOrDefault(p => p.Id == 0x5bc1ad3f) is { Id: 0x5bc1ad3f } pass
            ? Link(pass)
            : null;
    }

    public Inspection.PackagePass[] Select(Material m, bool waving)
    {
        if (selectors == null)
            return [];
        Dictionary<uint, uint> keys = [];
        foreach (var key in m.ShaderKeys)
            keys.TryAdd(key.Category, key.Value);
        const uint applyAlphaClip = 0xdcfc844e,
            alphaClipOn = 0x59c4e6db;
        const uint localReflection = 0x11433f2d,
            reflectionOn = 0x4ba77904;
        const uint getNormalMap = 0xcbdfd5ec,
            parallax = 0xd9fd8a1c,
            normalOn = 0xd9994ef1;
        const uint applyDetail = 0x6313fd87,
            detailOn = 0x7a3d9efd;
        const uint wavingAnimation = 0x105c6a52,
            wavingOn = 0xf801b859;
        bool background = m.Shader.Equals("bg.shpk", StringComparison.OrdinalIgnoreCase);
        Dictionary<uint, uint> draw = new()
        {
            [applyAlphaClip] = alphaClipOn,
            [localReflection] = reflectionOn,
            [getNormalMap] = background ? parallax : normalOn,
        };
        if (background)
            draw[applyDetail] = detailOn;
        if (waving)
            draw[wavingAnimation] = wavingOn;
        const uint mainView = 0xf43b2f35;
        const uint legacyView = 0xa8f9ffcc;
        var preferred = selectors.Resolve(keys, draw, mainView);
        var alternate = selectors.Resolve(keys, draw, legacyView);
        var result = new List<Inspection.PackagePass>();
        void Append(Inspection.PackageNode? node, int skip = 0)
        {
            if (node == null)
                return;
            foreach (var pass in node.Passes)
                if (
                    pass.Vertex < VertexCount
                    && pass.Pixel < PixelCount
                    && !result.Take(skip).Any(p => p.Id == pass.Id)
                )
                    result.Add(pass);
        }
        Append(preferred);
        Append(alternate, result.Count);
        return result.ToArray();
    }

    private const uint GBufferPass = 0x03ac862e;

    private static bool SameBindings(
        Inspection.PackageResource[] left,
        Inspection.PackageResource[] right
    ) =>
        left.Length == right.Length
        && left.All(binding =>
            right.Any(other =>
                binding.Slot == other.Slot && binding.Id == other.Id && binding.Size == other.Size
            )
        );

    private static bool MatchesSlots(
        Inspection.PackageResource[] bindings,
        string[] expected,
        string? optional = null
    )
    {
        if (
            bindings.Length != expected.Length
            && (optional == null || bindings.Length != expected.Length + 1)
        )
            return false;
        return bindings
            .OrderBy(binding => binding.Slot)
            .Select(
                (binding, index) =>
                    binding.Slot == index
                    && binding.Name == (index == expected.Length ? optional : expected[index])
            )
            .All(matches => matches);
    }

    internal Stage? BackgroundProgram(Inspection.PackagePass[] passes)
    {
        foreach (var pass in passes)
        {
            if (pass.Id != GBufferPass || GetStage(false, (int)pass.Pixel) is not { } stage)
                continue;
            if (
                MatchesSlots(
                    stage.Buffers,
                    [
                        "g_MaterialParameter",
                        "g_PbrParameterCommon",
                        "g_CameraParameter",
                        "g_InstancingData",
                        "g_WetnessParameter",
                    ]
                )
                || (
                    MatchesSlots(
                        stage.Buffers,
                        [
                            "g_MaterialParameter",
                            "g_PbrParameterCommon",
                            "cNoiseTables0",
                            "g_CameraParameter",
                            "g_InstancingData",
                            "g_WetnessParameter",
                        ]
                    )
                    && stage.Buffers.Any(buffer =>
                        buffer.Name == "cNoiseTables0" && buffer.Size == 256
                    )
                )
            )
                return stage;
        }
        return null;
    }

    // Character programs put the profile buffer before the material maps, and the
    // colour table and two tile arrays after them. Only the middle slots vary.
    internal Stage? CharacterProgram(Inspection.PackagePass[] passes, bool legacy)
    {
        foreach (var pass in passes)
        {
            if (
                pass.Id != GBufferPass
                || GetStage(false, (int)pass.Pixel) is not { } stage
                || !MatchesSlots(
                    stage.Buffers,
                    [
                        "g_MaterialParameter",
                        "g_PbrParameterCommon",
                        "g_CameraParameter",
                        "g_InstanceParameter",
                    ],
                    "g_DecalColor"
                )
            )
                continue;
            var ordered = stage.Textures.OrderBy(binding => binding.Slot).ToArray();
            if (
                ordered.Length < (legacy ? 5 : 6)
                || ordered.Where((binding, index) => binding.Slot != index).Any()
                || (!legacy && ordered[0].Name != "g_ShaderTypeParameter")
                || ordered[^3].Name != "g_SamplerTable"
                || ordered[^2].Name != "g_SamplerTileOrb"
                || ordered[^1].Name != "g_SamplerTileNormal"
            )
                continue;
            return stage;
        }
        return null;
    }

    // SHPK indices vary across game versions. Match the selected G-buffer pass by register layout.
    internal Stage? CustomizationProgram(
        Inspection.PackagePass[] passes,
        string[] textures,
        string[] extraBuffers
    )
    {
        foreach (var pass in passes)
        {
            if (pass.Id != GBufferPass || GetStage(false, (int)pass.Pixel) is not { } stage)
                continue;
            if (
                MatchesSlots(stage.Textures, textures)
                && MatchesSlots(
                    stage.Buffers,
                    [
                        "g_MaterialParameter",
                        "g_PbrParameterCommon",
                        "g_CameraParameter",
                        "g_InstanceParameter",
                        .. extraBuffers,
                        "g_CustomizeParameter",
                    ]
                )
            )
                return stage;
        }
        return null;
    }

    // Existing adapter inputs are ordered for a particular resource signature.
    internal byte[]? CompatibleProgram(int adapter, Inspection.PackagePass[] passes)
    {
        var layout = GetStage(false, adapter);
        if (layout == null)
            return null;
        foreach (var pass in passes)
            if (
                pass.Id == GBufferPass
                && GetStage(false, (int)pass.Pixel) is { } wanted
                && SameBindings(wanted.Textures, layout.Textures)
                && SameBindings(wanted.Buffers, layout.Buffers)
            )
                return wanted.Code;
        return layout.Code;
    }

    internal byte[]? IrisDiffuse { get; private set; }

    public enum VertexIssue
    {
        None,
        MissingPass,
        MissingProgram,
        WindVariant,
        MissingTransform,
        UnsupportedTexture,
        UnsupportedBuffer,
    }

    public readonly record struct VertexSelection(
        Stage? Program,
        VertexIssue Issue,
        string? Resource = null
    );

    readonly ConcurrentDictionary<(byte[] Pixel, bool Waving), Lazy<VertexSelection>> geometry =
        new();

    internal VertexSelection Geometry(byte[] pixel, Inspection.PackagePass[] passes, bool waving)
    {
        VertexSelection Inspect(Inspection.PackagePass pass)
        {
            if (GetStage(true, (int)pass.Vertex) is not { } vs)
                return new(null, VertexIssue.MissingProgram);
            if (vs.Buffers.Any(binding => binding.Name == "g_WavingParam") != waving)
                return new(null, VertexIssue.WindVariant);
            if (
                !vs.Buffers.Any(binding =>
                    binding.Name is "g_WorldViewMatrix" or "g_InstancingData"
                )
            )
                return new(null, VertexIssue.MissingTransform);
            if (
                vs.Textures.Length != 0
                && !vs.Buffers.Any(binding => binding.Name == "g_ConnectionVertex")
            )
                return new(null, VertexIssue.UnsupportedTexture, vs.Textures[0].Name);
            foreach (var binding in vs.Buffers)
                if (
                    binding.Name
                    is not (
                        "g_CameraParameter"
                        or "g_WorldViewMatrix"
                        or "g_InstancingData"
                        or "g_InstanceParameter"
                        or "g_ModelParameter"
                        or "g_MaterialParameter"
                        or "g_ConnectionVertex"
                        or "g_PreviousInstancingData"
                        or "g_WavingParam"
                        or "g_PreviousWavingParam"
                    )
                )
                    return new(null, VertexIssue.UnsupportedBuffer, binding.Name);
            return new(vs, VertexIssue.None);
        }
        VertexSelection? original = null;
        foreach (var pass in passes)
            if (pass.Id == GBufferPass && GetStage(false, (int)pass.Pixel)?.Code == pixel)
            {
                var result = Inspect(pass);
                if (result.Program != null)
                    return result;
                original ??= result;
            }
        var alternate = geometry
            .GetOrAdd(
                (pixel, waving),
                _ => new Lazy<VertexSelection>(() =>
                {
                    VertexSelection? failure = null;
                    if (selectors != null && LoadedStageIndex(false, pixel) is int index)
                        foreach (var node in selectors.Nodes)
                        foreach (var pass in node.Passes)
                            if (pass.Id == GBufferPass && pass.Pixel == index)
                            {
                                var result = Inspect(pass);
                                if (result.Program != null)
                                    return result;
                                failure ??= result;
                            }
                    return failure ?? new VertexSelection(null, VertexIssue.MissingPass);
                })
            )
            .Value;
        return alternate.Program == null && original.HasValue ? original.Value : alternate;
    }

    internal byte[] Constants(Material m)
    {
        var result = (byte[])initial.Clone();
        foreach (var e in m.Constants)
        {
            if (!slots.TryGetValue(e.Id, out var slot) || e.Offset + e.Size > m.Data.Length)
                continue;
            Array.Copy(m.Data, e.Offset, result, slot.Offset, Math.Min(slot.Length, (int)e.Size));
        }
        return result;
    }

    readonly Dictionary<string, uint> textures = new(StringComparer.Ordinal);

    #region Properties

    public int VertexCount { get; }
    public int PixelCount { get; }
    public uint Version { get; }
    public byte[]? HairDepthCandidate { get; }
    public int HairPixelShader { get; } = -1;
    public IEnumerable<string> TextureNames => textures.Keys;
    public uint NormalId => textures.GetValueOrDefault("g_SamplerNormal");
    public uint MaskId => textures.GetValueOrDefault("g_SamplerMask");

    #endregion

    public uint Sampler(string name) => textures.GetValueOrDefault(name);

    public static Dx11ShaderPack? Open(IO.PackCollection packs, string shader)
    {
        if (
            !shader.EndsWith(".shpk", StringComparison.OrdinalIgnoreCase)
            || shader.Length > 96
            || shader.Any(c => !char.IsAsciiLetterOrDigit(c) && c is not ('_' or '.' or '-'))
        )
            return null;
        return Packs
            .GetValue(packs, _ => new(StringComparer.OrdinalIgnoreCase))
            .GetOrAdd(shader, name => new(() => Load(packs, name)))
            .Value;
    }

    static Dx11ShaderPack? Load(IO.PackCollection p, string name)
    {
        try
        {
            if (
                p.TryGetFile("shader/sm5/shpk/" + name, out var file)
                && file.CommonHeader.Length <= 96 << 20
            )
                return new Dx11ShaderPack(
                    file.GetData(),
                    name.Equals("hair.shpk", StringComparison.OrdinalIgnoreCase),
                    name.ToLowerInvariant()
                );
        }
        catch (Exception e) when (e is not (OutOfMemoryException or OperationCanceledException)) { }
        return null;
    }

    public static byte[]? CopyPixelShader(IO.PackCollection packs) =>
        Standalone(packs, "shader/sm5/shcd/copyps.shcd");

    internal static byte[]? Standalone(IO.PackCollection packs, string path, uint? hash = null)
    {
        try
        {
            IO.File file;
            if (hash is { } key)
            {
                if (
                    !packs.TryGetPack(path + "/_", out var pack)
                    || pack.Source is not IO.IndexSource index
                    || !index.TryGetDirectory(path, out var directory)
                    || !directory.TryGetFile(key, out file)
                )
                    return null;
            }
            else if (!packs.TryGetFile(path, out file))
                return null;
            if (file.CommonHeader.Length > 65536)
                return null;
            var data = file.GetData();
            if (!data.AsSpan().StartsWith("ShCd"u8))
                return null;
            var code = Inspection.ShaderFile.Read(data).Programs[0].Dxbc();
            return code.IsEmpty ? null : code.ToArray();
        }
        catch (Exception ex)
            when (ex is IOException or InvalidDataException or NotSupportedException) { }
        return null;
    }

    public Dx11ShaderPack(byte[] data, bool hair = false, string shader = "")
    {
        var file = Inspection.ShaderFile.Read(data);
        if (file.DirectX != "DX11" || file.Package is not { } package)
            throw new InvalidDataException("Expected DX11 SHPK");
        selectors = package;
        Version = file.Version;
        if (file.Programs.Length > 65536 || package.ParameterBufferSize > 65536)
            throw new InvalidDataException("Excessive DX11 program or parameter count");
        int vertexCount = 0;
        var pixelTextures = new List<HashSet<uint>>();
        foreach (var program in file.Programs)
        {
            bool vertex = program.Stage == Inspection.ShaderStageKind.Vertex;
            if (!vertex && program.Stage != Inspection.ShaderStageKind.Pixel)
                continue;
            int index = vertex ? vertexCount++ : pixelTextures.Count;
            stages[(vertex, index)] = new(() => CreateStage(program));
            if (vertex)
                continue;
            bool native = program.Blob.Span.StartsWith("DXBC"u8);
            if (hair && index == 0 && program.Blob.Length is > 32 and < 8192 && native)
                HairDepthCandidate = program.Blob.ToArray();
            pixelTextures.Add(
                native
                    ? program
                        .Bindings()
                        .Where(binding => binding.Band == Inspection.ShaderBand.Texture)
                        .Select(binding => binding.Id)
                        .ToHashSet()
                    : []
            );
        }
        VertexCount = vertexCount;
        PixelCount = pixelTextures.Count;
        initial = new byte[((int)package.ParameterBufferSize + 15) & ~15];
        package.Defaults.Span.CopyTo(initial);
        foreach (var parameter in package.Parameters)
        {
            int offset = parameter.Offset,
                length = parameter.Size;
            if (offset + length <= initial.Length)
                slots[parameter.Id] = (offset, length);
            if (offset + length > package.Defaults.Length || length > 64 || length % 4 != 0)
                continue;
            defaults[parameter.Id] = Enumerable
                .Range(0, length / 4)
                .Select(channel => BitConverter.ToSingle(initial, offset + 4 * channel))
                .ToArray();
        }
        foreach (var texture in package.Textures)
            textures[texture.Name] = texture.Id;
        if (shader == "iris.shpk")
        {
            var diffuse = Sampler("g_SamplerDiffuse");
            int index = pixelTextures.FindIndex(ids => ids.SetEquals([diffuse, NormalId, MaskId]));
            if (index >= 0)
                IrisDiffuse = GetStage(false, index)?.Code;
        }
        if (NormalId != 0 && MaskId != 0)
            HairPixelShader = pixelTextures.FindIndex(ids =>
                ids.Contains(NormalId) && ids.Contains(MaskId)
            );
    }

    private static Stage? CreateStage(Inspection.ShaderProgram program)
    {
        if (program.Uavs != 0 || program.Blob.Span.IndexOf("DXBC"u8) > 32)
            return null;
        var code = program.Dxbc();
        if (code.IsEmpty)
            return null;
        Inspection.PackageResource[] Resources(Inspection.ShaderBand band) =>
            program
                .Bindings()
                .Where(binding => binding.Band == band)
                .Select(Inspection.PackageResource.FromBinding)
                .ToArray();
        return new(
            code.ToArray(),
            Resources(Inspection.ShaderBand.Constant),
            Resources(Inspection.ShaderBand.Sampler),
            Resources(Inspection.ShaderBand.Texture)
        );
    }

    internal float Parameter(Material material, uint key, int channel, float fallback)
    {
        foreach (var entry in material.Constants)
            if (
                entry.Id == key
                && entry.Size >= 4 * (channel + 1)
                && entry.Offset + entry.Size <= material.Data.Length
            )
            {
                float value = BitConverter.ToSingle(material.Data, entry.Offset + channel * 4);
                if (float.IsFinite(value))
                    return value;
            }
        return
            defaults.TryGetValue(key, out var values)
            && channel < values.Length
            && float.IsFinite(values[channel])
            ? values[channel]
            : fallback;
    }

    public static bool SupportsDepthOrCopy(string assembly, bool hair)
    {
        var lines = assembly
            .Split('\n')
            .Select(l => l.Trim())
            .Where(l => l != "" && !l.StartsWith("//"))
            .ToArray();
        if (
            lines.Length == 0
            || lines[0] != "ps_5_0"
            || lines.Count(l => l.StartsWith("dcl_resource")) != 1
            || !lines.Contains("dcl_resource_texture2d (float,float,float,float) t0")
            || !lines.Contains("dcl_output o0.xyzw")
            || !lines.Contains("dcl_sampler s0, mode_default")
        )
            return false;
        if (hair)
        {
            if (
                !lines.Contains("dcl_input_ps linear v1.w")
                || !lines.Contains("dcl_input_ps linear v2.xy")
                || !lines.Contains("dcl_constantbuffer CB0[17], immediateIndexed")
                || !lines.Contains("dcl_constantbuffer CB1[1], immediateIndexed")
                || !lines.Contains("discard_nz r0.x")
                || !lines.Contains("max r0.y, cb0[0].w, l(0.500000)")
                || !lines.Contains("mad r0.x, r0.x, v1.w, -r0.y")
                || lines.Length != 18
            )
                return false;
        }
        else if (
            !lines.Contains("dcl_input_ps linear v1.xy")
            || !lines.Any(l => l.EndsWith("o0.xyzw, v1.xyxx, t0.xyzw, s0"))
            || lines.Length != 8
        )
            return false;
        return true;
    }

    public enum CrystalReflection
    {
        None,
        Cube,
        SphereArray,
        Custom,
    }

    public static bool SupportsGBuffer(
        string assembly,
        int kind,
        int inputs,
        bool backgroundDetail = false,
        CrystalReflection crystal = CrystalReflection.None
    )
    {
        var lines = assembly
            .Split('\n')
            .Select(l => l.Trim())
            .Where(l => l.StartsWith("dcl_"))
            .ToArray();
        if (crystal != CrystalReflection.None)
        {
            string dimension = crystal switch
            {
                CrystalReflection.Cube => "texturecube",
                CrystalReflection.SphereArray => "texture2darray",
                _ => "texture2d",
            };
            return inputs == (crystal == CrystalReflection.Custom ? 4 : 3)
                && lines.Contains("dcl_output o2.xyzw")
                && lines.Contains("dcl_output o4.xyzw")
                && lines.Contains("dcl_input_ps linear v4.xyzw")
                && lines.Count(line => line.StartsWith("dcl_resource")) == 4
                && lines.Count(line => line.StartsWith("dcl_resource_texture2d ")) == inputs
                && lines.Any(line =>
                    line.StartsWith("dcl_resource_" + dimension + " ") && line.EndsWith(" t3")
                )
                && !lines.Any(line => line.StartsWith("dcl_uav"));
        }
        if (backgroundDetail)
        {
            // Detail-enabled BG variants carry extra UVs and two array SRVs.
            return (kind is 5 or 6)
                && lines.Contains("dcl_output o2.xyzw")
                && lines.Contains("dcl_output o4.xyzw")
                && lines.Contains("dcl_input_ps linear v4.xyzw")
                && lines.Count(line => line.StartsWith("dcl_resource")) == inputs + 2
                && lines.Count(line => line.StartsWith("dcl_resource_texture2d ")) == inputs
                && lines.Count(line => line.StartsWith("dcl_resource_texture2darray ")) == 2
                && !lines.Any(line => line.StartsWith("dcl_uav"));
        }
        if (kind is 9 or 10 or 11)
        {
            int structured = kind == 10 ? 0 : 1;
            int maps = inputs + (kind == 11 ? 0 : 1); // Colour table is a separate SRV.
            return lines.Contains("dcl_output o2.xyzw")
                && lines.Contains("dcl_input_ps linear v8.xyw")
                && lines.Count(l => l.StartsWith("dcl_resource")) == maps + 2 + structured
                && lines.Count(l => l.StartsWith("dcl_resource_texture2d ")) == maps
                && lines.Count(l => l.StartsWith("dcl_resource_texture2darray ")) == 2
                && (structured == 0 || lines.Contains("dcl_resource_structured t0, 128"))
                && !lines.Any(l => l.StartsWith("dcl_uav"));
        }
        if (
            !lines.Contains("dcl_output o2.xyzw")
            || !lines.Contains("dcl_output o4.xyzw")
            || lines.Count(l => l.StartsWith("dcl_resource")) != inputs
            || lines.Count(l => l.StartsWith("dcl_resource_texture2d ")) != inputs
            || lines.Any(l => l.StartsWith("dcl_uav"))
        )
            return false;
        if (kind == 5 && lines.Contains("dcl_input_ps linear v5.w"))
            return true;
        if (
            !lines.Contains(
                kind switch
                {
                    1 => "dcl_input_ps linear v9.xyw",
                    2 => "dcl_input_ps linear v7.xyw",
                    3 => "dcl_input_ps linear v2.xy",
                    7 => "dcl_input_ps linear v8.xyw",
                    8 => "dcl_input_ps linear v7.xyw",
                    _ => "dcl_input_ps linear v4.w",
                }
            )
        )
            return false;
        return true;
    }
}
