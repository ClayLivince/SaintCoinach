#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using SaintCoinach.Imaging;
using SaintCoinach.Inspection;

namespace SaintCoinach.Graphics.Scene;

using SaintCoinach.Graphics.Effect;
using Vector4 = System.Numerics.Vector4;

public sealed record Atmosphere(
    Pixels? Sky,
    int Depth,
    Vector4 Sun,
    Vector4 Light,
    Vector4 Fog,
    Vector4 Air,
    Vector4 Wind,
    Matrix4x4 Harmonics,
    Vector4 Haze,
    Vector4 Upper
)
{
    #region Properties

    public ShPk.Dx11ShaderPack.Pair? SheetProgram { get; init; }
    public ShPk.Dx11ShaderPack.Pair? BandProgram { get; init; }
    public byte[]? FogProgram { get; init; }
    public Matrix4x4 QuadraticHarmonics { get; init; }
    public Vector4 ZonalHarmonics { get; init; }
    public float ExposureKey { get; init; } = .18f;
    public float AdaptationRate { get; init; } = 2;
    public float BloomThreshold { get; init; } = .95f;
    public uint WeatherId { get; init; }
    public float DaySeconds { get; init; }
    public Vector4 Glow { get; init; }
    public Vector4 Scatter { get; init; }
    public float MinimumOpacity { get; init; }
    public StarField? Stars { get; init; }
    public Vector4 StarIntensity { get; init; }
    public Precipitation? Rain { get; init; }
    public Precipitation? Snow { get; init; }
    public float Reach { get; init; }
    public float Darkness => Math.Clamp((-Sun.Y + .08f) / .25f, 0, 1);
    public float LampGain => Sky == null ? 1 : .15f + .85f * Darkness;
    public Pixels? CloudSheet { get; init; }
    public Pixels? CloudBand { get; init; }
    public Vector4 CloudDiffuse { get; init; }
    public Vector4 CloudAmbient { get; init; }

    #endregion
}

public sealed record StarField(
    byte[] Vertex,
    byte[] Pixel,
    Pixels Points,
    Pixels Band,
    Pixels Noise
);

public sealed partial class Scene
{
    #region Fields

    static readonly System.Runtime.CompilerServices.ConditionalWeakTable<
        IO.PackCollection,
        Lazy<byte[]?>
    > fogPrograms = new();
    static readonly System.Runtime.CompilerServices.ConditionalWeakTable<
        IO.PackCollection,
        Lazy<StarField?>
    > stars = new();

    #endregion

    static StarField? StarProgram(IO.PackCollection packs)
    {
        Pixels? Layer(int i)
        {
            string path = $"bgcommon/nature/star/texture/star{i}.tex";
            return
                packs.TryGetFile(path, out var file) && TextureDecoder.Open(file, path) is { } image
                ? TextureDecoder.MaterialMap(image, 2048, default)
                : null;
        }
        try
        {
            return
                ShPk.Dx11ShaderPack.Standalone(packs, "shader/sm5/shcd/starvs0_gu.shcd") is { } vs
                && ShPk.Dx11ShaderPack.Standalone(packs, "shader/sm5/shcd/starps0_gu.shcd")
                    is { } ps
                && Layer(0) is { } a
                && Layer(1) is { } b
                && Layer(2) is { } c
                ? new(vs, ps, a, b, c)
                : null;
        }
        catch (Exception e) when (e is not (OutOfMemoryException or OperationCanceledException))
        {
            System.Diagnostics.Debug.WriteLine(e);
            return null;
        }
    }

    #region Properties

    public AmbFile? Ambient { get; private set; }

    #endregion
    static readonly System.Runtime.CompilerServices.ConditionalWeakTable<
        IO.PackCollection,
        Lazy<AmbFile?>
    > skyLights = new();

    static AmbFile? LoadLight(IO.PackCollection packs)
    {
        try
        {
            if (packs.TryGetFile("bgcommon/nature/sky/ambient/skylight.amb", out var file))
                return AmbFile.Read(file.GetData());
        }
        catch (Exception e) when (e is System.IO.IOException or System.IO.InvalidDataException) { }
        return null;
    }

    (Matrix4x4 Linear, Matrix4x4 Quadratic, Vector4 Zonal) Harmonics(
        WeatherProfile weather,
        float time,
        float saturation
    )
    {
        Matrix4x4 matrix = default,
            quadratic = default;
        Vector4 zonal = default;
        var local = Ambient?.Tracks.FirstOrDefault(t => t.Samples.Length > 0);
        var light =
            worldPacks == null
                ? null
                : skyLights.GetValue(worldPacks, p => new(() => LoadLight(p))).Value;
        var global = light?.Tracks.FirstOrDefault(t => t.Id == weather.Parameter);
        void Add(AmbientTrack? track, float tint)
        {
            if (track == null || track.Samples.Length == 0)
                return;
            var keys = track.Samples.Span;
            int n = keys.Length;
            float step = 86400f / n;
            int next = 0;
            while (next < n && (keys[next].Seconds ?? step * next) <= time)
                next++;
            int lo = (next + n - 1) % n,
                hi = next % n;
            float start = (keys[lo].Seconds ?? step * lo) - (next == 0 ? 86400 : 0);
            float end = (keys[hi].Seconds ?? step * hi) + (next == n ? 86400 : 0);
            float mix = end > start ? Math.Clamp((time - start) / (end - start), 0, 1) : 0;
            // Real SH basis convolved with a cosine lobe. Bands 0, 1 and 2
            // use factors pi, 2*pi/3 and pi/4. Store xy, yz, xz, x²-y² together.
            ReadOnlySpan<int> basis = [3, 1, 2, 0, 4, 5, 7, 8, 6];
            ReadOnlySpan<float> normalization =
            [
                1.0233267f,
                1.0233267f,
                1.0233267f,
                .8862269f,
                .8580855f,
                .8580855f,
                .8580855f,
                .4290428f,
                .247708f,
            ];
            for (int k = 0; k < basis.Length; k++)
            {
                System.Numerics.Vector3 rgb = default;
                for (int j = 0; j < 3; j++)
                {
                    int index = 9 * j + basis[k];
                    rgb[j] =
                        float.Lerp(keys[lo].Coefficients[index], keys[hi].Coefficients[index], mix)
                        * normalization[k];
                }
                float grey = (rgb.X + rgb.Y + rgb.Z) / 3;
                for (int j = 0; j < 3; j++)
                {
                    float value = float.Lerp(grey, rgb[j], tint);
                    if (k < 4)
                        matrix[j, k] += value;
                    else if (k < 8)
                        quadratic[j, k - 4] += value;
                    else
                        zonal[j] += value;
                }
            }
            matrix.M44 = 1;
        }
        Add(local, saturation);
        Add(global, 1);
        return (matrix, quadratic, zonal);
    }

    readonly Dictionary<string, (Pixels? Map, int Depth)> skies = new();

    (Pixels?, int) Sky(WeatherProfile weather)
    {
        if (worldPacks == null || weather.SkyPath() is not { } path)
            return default;
        lock (skies)
        {
            if (skies.TryGetValue(path, out var held))
                return held;
            try
            {
                if (
                    worldPacks.TryGetFile(path, out var file)
                    && file is ImageFile image
                    && (int)image.Format == 0x1450
                    && image.Width > 0
                    && image.Height > 0
                    && image.Depth >= 24
                    && (long)image.Width * image.Height * image.Depth <= 1048576
                )
                {
                    var data = image.GetData();
                    if (data.Length >= 4 * image.Width * image.Height * image.Depth)
                        return skies[path] = (
                            new Pixels(image.Width, image.Height * image.Depth, data),
                            image.Depth
                        );
                }
            }
            catch (Exception e)
                when (e
                        is System.IO.IOException
                            or System.IO.InvalidDataException
                            or ArgumentException
                )
            {
                System.Diagnostics.Debug.WriteLine(e.Message);
            }
            return skies[path] = default;
        }
    }

    readonly Dictionary<string, Pixels?> clouds = new();

    Pixels? Cloud(EnvironmentSample<EnvironmentData.Cloud>? sample, bool band)
    {
        if (
            worldPacks == null
            || (band ? sample?.Before.AltCloud : sample?.Before.MainCloud) is not uint id
            || id is 0 or > 65535
        )
            return null;
        string path = $"bgcommon/nature/cloud/texture/{(band ? "cloudside" : "cloud")}_{id:D3}.tex";
        lock (clouds)
        {
            if (clouds.TryGetValue(path, out var held))
                return held;
            try
            {
                if (worldPacks.TryGetFile(path, out var file) && file is ImageFile image)
                    return clouds[path] = TextureDecoder.MaterialMap(image, 1024, default);
            }
            catch (Exception e)
                when (e
                        is System.IO.IOException
                            or System.IO.InvalidDataException
                            or ArgumentException
                            or NotSupportedException
                )
            {
                System.Diagnostics.Debug.WriteLine(e.Message);
            }
            return clouds[path] = null;
        }
    }

    public Atmosphere SampleWeather(WeatherProfile weather, float seconds, float tiltDegrees = 30)
    {
        var tone = weather.Sample<EnvironmentData.ToneMapping>(
            EnvironmentKind.ToneMapping,
            seconds
        );
        var cloud = weather.Sample<EnvironmentData.Cloud>(EnvironmentKind.Cloud, seconds);
        var sheet = Cloud(cloud, false);
        var band = Cloud(cloud, true);
        var pack =
            worldPacks == null || sheet == null && band == null
                ? null
                : ShPk.Dx11ShaderPack.Open(worldPacks, "cloud.shpk");
        var diffuse = cloud?.Color(k => k.DiffuseColor) ?? Vector4.One;
        var ambient = cloud?.Color(k => k.AmbientColor) ?? Vector4.One;
        diffuse.W = sheet == null ? 0 : Math.Clamp(cloud!.Scalar(k => k.MainIntensity, 1), 0, 1);
        ambient.W = band == null ? 0 : Math.Clamp(cloud!.Scalar(k => k.AltIntensity, 1), 0, 1);
        var key = weather.Sample<EnvironmentData.GlobalLighting>(
            EnvironmentKind.GlobalLighting,
            seconds
        );
        var fog = weather.Sample<EnvironmentData.VerticalFog>(EnvironmentKind.VerticalFog, seconds);
        var star = weather.Sample<EnvironmentData.Starfield>(EnvironmentKind.Starfield, seconds);
        var intensity = new Vector4(
            star?.Scalar(k => k.AIntensity) ?? 0,
            star?.Scalar(k => k.BIntensity) ?? 0,
            star?.Scalar(k => k.CIntensity) ?? 0,
            star?.Scalar(k => k.Unknown) ?? 0
        );
        var wind = weather.Sample<EnvironmentData.Wind>(EnvironmentKind.Wind, seconds);
        var (sky, depth) = Sky(weather);
        float hour = (seconds % 86400 + 86400) % 86400 / 3600;
        float turn = (hour - 6) * MathF.PI / 12,
            tilt = tiltDegrees * MathF.PI / 180;
        var sun = new Vector4(
            MathF.Cos(turn),
            MathF.Sin(turn) * MathF.Cos(tilt),
            MathF.Sin(turn) * MathF.Sin(tilt),
            hour
        );
        var light =
            key == null
                ? Vector4.One
                : key.Color(k => k.SunlightColor) + key.Color(k => k.MoonlightColor);
        light.W = Math.Max(0, key?.Scalar(k => k.AmbientLightScale, 1) ?? 1);
        bool height = fog?.Before.UseHeightFogUpdate is byte use && use != 0;
        float baseHeight = fog?.Scalar(k => k.ExpFogHeight) ?? 0;
        Vector4 Layer(
            Func<EnvironmentData.VerticalFog, float?> falloff,
            Func<EnvironmentData.VerticalFog, float?> density,
            float level,
            float near
        ) =>
            height
                ? new(
                    Math.Max(0, fog!.Scalar(falloff)) / 20,
                    Math.Max(0, fog.Scalar(density)) / 100,
                    level,
                    near
                )
                : default;
        var air = new Vector4(
            fog?.Scalar(k => k.FogStartDistance) ?? 0,
            Math.Max(0, fog?.Scalar(k => k.FogIntensity0) ?? 0) / 1000,
            fog?.Scalar(k => k.FogFadeDistance) ?? 0,
            Math.Clamp(fog?.Scalar(k => k.FogIntensity1) ?? 0, 0, 1)
        );
        float angle = (wind?.Scalar(k => k.Layer0AzimuthDegrees) ?? 0) * MathF.PI / 180;
        float strength = Math.Clamp(wind?.Scalar(k => k.Layer0MaxStrength) ?? 0, 0, 20) * .15f;
        float secondaryAngle = (wind?.Scalar(k => k.Layer1AzimuthDegrees) ?? 0) * MathF.PI / 180;
        float secondaryStrength =
            Math.Clamp(wind?.Scalar(k => k.Layer1MaxStrength) ?? 0, 0, 20) * .15f;
        var lighting = Harmonics(
            weather,
            hour * 3600,
            key?.Scalar(k => k.AmbientLightSaturation, 1) ?? 1
        );
        return new(
            sky,
            depth,
            sun,
            light,
            fog?.Color(k => k.FogColor) ?? default,
            air,
            new(
                MathF.Sin(angle) * strength + MathF.Sin(secondaryAngle) * secondaryStrength,
                MathF.Cos(angle) * strength + MathF.Cos(secondaryAngle) * secondaryStrength,
                Math.Max(1, wind?.Scalar(k => k.Layer0Wavelength) ?? 1),
                0
            ),
            lighting.Linear,
            Layer(
                k => k.FogHeightFalloff,
                k => k.FogDensityPercent,
                baseHeight,
                fog?.Scalar(k => k.StartDistance) ?? 0
            ),
            Layer(
                k => k.FogHeightFalloff2,
                k => k.FogDensity2Percent,
                baseHeight + (fog?.Scalar(k => k.ExpFogHeight2Delta) ?? 0),
                0
            )
        )
        {
            QuadraticHarmonics = lighting.Quadratic,
            ZonalHarmonics = lighting.Zonal,
            ExposureKey = Math.Clamp(
                tone?.Scalar(key => key.AdaptedLuminanceParameterW, .18f) ?? .18f,
                .04f,
                .6f
            ),
            AdaptationRate = Math.Clamp(tone?.Scalar(key => key.AdaptationRate, 2) ?? 2, .05f, 12),
            BloomThreshold = Math.Clamp(
                tone?.Scalar(key => key.ToneMapParameterY, .95f) ?? .95f,
                .5f,
                1.5f
            ),
            WeatherId = weather.Id,
            DaySeconds = seconds,
            CloudSheet = sheet,
            CloudBand = band,
            SheetProgram = sheet == null ? null : pack?.Cloud(false),
            BandProgram = band == null ? null : pack?.Cloud(true),
            Stars =
                worldPacks != null && intensity.W > 0 && (intensity.Y > 0 || intensity.Z > 0)
                    ? stars.GetValue(worldPacks, packs => new(() => StarProgram(packs))).Value
                    : null,
            StarIntensity = intensity,
            FogProgram =
                worldPacks != null && (air.Y > 0 || height)
                    ? fogPrograms
                        .GetValue(
                            worldPacks,
                            packs =>
                                new(() =>
                                    ShPk.Dx11ShaderPack.Standalone(
                                        packs,
                                        "shader/sm5/posteffect",
                                        0xe8bf3721
                                    )
                                )
                        )
                        .Value
                    : null,
            Glow = fog?.Color(k => k.DirectionalInscatteringColor) ?? default,
            Scatter = new(
                height ? 1 : 0,
                fog?.Scalar(k => k.DirectionalInscatteringColorIntensity) ?? 0,
                fog?.Scalar(k => k.DirectionalInscatteringExponent) ?? 0,
                fog?.Scalar(k => k.DirectionalInscatteringStartDistance) ?? 0
            ),
            MinimumOpacity = fog?.Scalar(k => k.FogMinOpacity) ?? 0,
            Rain = Precipitation.Read(weather, seconds, false),
            Snow = Precipitation.Read(weather, seconds, true),
            Reach = cloud?.Scalar(k => k.MainIntensity, .9f) ?? .9f,
            CloudDiffuse = diffuse,
            CloudAmbient = ambient,
        };
    }
}
