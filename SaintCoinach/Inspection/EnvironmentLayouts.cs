// Layouts adapted from ironworks envs.rs (see licenses/ironworks.txt).
#nullable enable

namespace SaintCoinach.Inspection;

public enum EnvironmentKind : uint
{
    GlobalLighting = 0,
    FakeSpecular = 1,
    Cloud = 2,
    Rain = 3,
    Snow = 4,
    Dust = 5,
    Wind = 6,
    LightShaft = 7,
    Wetness = 8,
    ToneMapping = 9,
    ColorFilter = 10,
    Effect = 11,
    Starfield = 12,
    VerticalFog = 13,
    Unknown = 14,
    AmbientSoundPaths = 20,
    AmbientSoundFlags = 21,
    ObjectVisibility = 29,
    ObjectTransform = 30,
    ObjectRotation = 32,
    ObjectOscillator = 31,
    ObjectRGBColor = 33,
    ObjectRGBAColor = 35,
    ObjectRGBColorPair = 34,
}

public abstract record EnvironmentData
{
    public sealed record GlobalLighting : EnvironmentData
    {
        #region Properties
        public EnvironmentColor SunlightColor { get; init; }
        public float AmbientLightScale { get; init; }
        public float AmbientLightSaturation { get; init; }
        public float AmbientAttenuation { get; init; }
        public EnvironmentColor ExtraAmbientColor { get; init; }
        public EnvironmentColor MoonlightColor { get; init; }
        public float ExtraAmbientColorWeight { get; init; }
        public float ExtraParam { get; init; }
        public float Parameter0 { get; init; }
        public float Parameter1 { get; init; }
        public float? HueShift { get; init; }
        #endregion
    }

    public sealed record FakeSpecular : EnvironmentData
    {
        #region Properties
        public EnvironmentColor Color0 { get; init; }
        public EnvironmentColor Color1 { get; init; }
        public EnvironmentColor Color2 { get; init; }
        public float Elevation0Degrees { get; init; }
        public float Elevation1Degrees { get; init; }
        public float Elevation2Degrees { get; init; }
        public float RotationDegrees { get; init; }
        #endregion
    }

    public sealed record Cloud : EnvironmentData
    {
        #region Properties
        public uint MainCloud { get; init; }
        public uint AltCloud { get; init; }
        public float MainIntensity { get; init; }
        public float AltIntensity { get; init; }
        public EnvironmentColor DiffuseColor { get; init; }
        public EnvironmentColor AmbientColor { get; init; }
        #endregion
    }

    public sealed record Precipitation : EnvironmentData
    {
        #region Properties
        public float Density { get; init; }
        public float Weight { get; init; }
        public float OscillationSpread { get; init; }
        public float OscillationFrequency { get; init; }
        public float DistanceResponseProfile { get; init; }
        public float ExtraParam { get; init; }
        public float ModulationRate { get; init; }
        public EnvironmentColor Color { get; init; }
        public uint Flags { get; init; }
        #endregion
    }

    public sealed record Wind : EnvironmentData
    {
        #region Properties
        public float Layer0AzimuthDegrees { get; init; }
        public float Unknown { get; init; }
        public float Layer0MaxStrength { get; init; }
        public float? Layer1AzimuthDegrees { get; init; }
        public float? Layer0Wavelength { get; init; }
        public float? Layer1MaxStrength { get; init; }
        public float? Layer1Wavelength { get; init; }
        public float? Layer0MinStrength { get; init; }
        public float? Layer1MinStrength { get; init; }
        #endregion
    }

    public sealed record LightShaft : EnvironmentData
    {
        #region Properties
        public uint Unknown { get; init; }
        public EnvironmentColor Color0 { get; init; }
        public EnvironmentColor RadianceColor { get; init; }
        public float Scale { get; init; }
        public float SomeParam { get; init; }
        #endregion
    }

    public sealed record Wetness : EnvironmentData
    {
        #region Properties
        public float Unknown { get; init; }
        public float WorldWetnessParameter1 { get; init; }
        public float WorldWetnessParameter0 { get; init; }
        public float CharacterWetness { get; init; }
        #endregion
    }

    public sealed record ToneMapping : EnvironmentData
    {
        #region Properties
        public float AdaptationRate { get; init; }
        public float AdaptedLuminanceParameterW { get; init; }
        public float AdaptedLuminanceParameterX { get; init; }
        public float AdaptedLuminanceParameterY { get; init; }
        public float ToneMapParameterY { get; init; }
        public float ToneMapParameterX { get; init; }
        #endregion
    }

    public sealed record ColorFilter : EnvironmentData
    {
        #region Properties
        public float Hue { get; init; }
        public float Saturation { get; init; }
        public float Brightness { get; init; }
        public float Contrast { get; init; }
        public EnvironmentColor FilterColor { get; init; }
        public float FilterIntensity { get; init; }
        public float Sepia { get; init; }
        public float Grayscale { get; init; }
        public float Negative { get; init; }
        public float LutInputBlackPoint { get; init; }
        public float LutInputWhitePoint { get; init; }
        public bool AlternateCurveLayout { get; init; }
        public float? DarkFilterSaturation { get; init; }
        public float? DarkFilterParameterX { get; init; }
        public float? DarkFilterParameterY { get; init; }
        public float? DarkFilterTintAmountAndParameterZ { get; init; }
        public EnvironmentColor? DarkFilterTintColor { get; init; }
        #endregion
    }

    public sealed record Effect : EnvironmentData
    {
        #region Properties
        public string[] Paths { get; init; } = [];
        public EnvironmentColor BackgroundTintColor { get; init; }
        public EnvironmentColor ForegroundTintColor { get; init; }
        public byte ForegroundEffectType { get; init; }
        public float EffectTransitionSeconds { get; init; }
        public EnvironmentColor UnknownRgbaColor { get; init; }
        public EnvironmentColor ThunderColor { get; init; }
        public float ThunderInterval { get; init; }
        public float BackgroundIntensity { get; init; }
        public float ForegroundIntensity { get; init; }
        public string? Effect0 => Paths.Length > 0 ? Paths[0] : null;
        public string? Effect1 => Paths.Length > 1 ? Paths[1] : null;
        #endregion
    }

    public sealed record Starfield : EnvironmentData
    {
        #region Properties
        public float AIntensity { get; init; }
        public float BIntensity { get; init; }
        public float CIntensity { get; init; }
        public float Unknown { get; init; }
        public EnvironmentColor MoonColor { get; init; }
        public float Unknown2 { get; init; }
        public float ProceduralStarIntensity { get; init; }
        #endregion
    }

    public sealed record VerticalFog : EnvironmentData
    {
        #region Properties
        public EnvironmentColor FogColor { get; init; }
        public float FogStartDistance { get; init; }
        public float FogIntensity0 { get; init; }
        public float FogFadeDistance { get; init; }
        public float FogIntensity1 { get; init; }
        public float FogParameter { get; init; }
        public float FogBlend { get; init; }
        public float? FogDensityPercent { get; init; }
        public float? ExpFogHeight { get; init; }
        public float? FogHeightFalloff { get; init; }
        public float? StartDistance { get; init; }
        public float? FogMinOpacity { get; init; }
        public float? FogDensity2Percent { get; init; }
        public float? ExpFogHeight2Delta { get; init; }
        public float? FogHeightFalloff2 { get; init; }
        public float? DirectionalInscatteringStartDistance { get; init; }
        public float? DirectionalInscatteringColorIntensity { get; init; }
        public float? DirectionalInscatteringExponent { get; init; }
        public EnvironmentColor? DirectionalInscatteringColor { get; init; }
        public byte? UseHeightFogUpdate { get; init; }
        #endregion
    }

    public sealed record Unknown14 : EnvironmentData
    {
        #region Properties
        public float Scalar0 { get; init; }
        public float Scalar1 { get; init; }
        public float Scalar2 { get; init; }
        public float Scalar3 { get; init; }
        public float Scalar4 { get; init; }
        public float Scalar5 { get; init; }
        public float Scalar6 { get; init; }
        public float Scalar7 { get; init; }
        #endregion
    }

    public sealed record AmbientSoundPaths : EnvironmentData
    {
        #region Properties
        public string[] Paths { get; init; } = [];
        public string? BackgroundLoop => Paths.Length > 0 ? Paths[0] : null;
        public string? SpotAmbience => Paths.Length > 1 ? Paths[1] : null;
        public string? SpecialSpot => Paths.Length > 2 ? Paths[2] : null;
        public string? ReservedPath => Paths.Length > 3 ? Paths[3] : null;
        public string? RandomGrassWind => Paths.Length > 4 ? Paths[4] : null;
        #endregion
    }

    public sealed record AmbientSoundFlags : EnvironmentData
    {
        #region Properties
        public bool AmbientSetting0Enabled { get; init; }
        public bool AmbientSetting1Enabled { get; init; }
        #endregion
    }

    public sealed record ObjectVisibility : EnvironmentData
    {
        #region Properties
        public ushort TransitionDurationCentiseconds { get; init; }
        public bool Visible { get; init; }
        #endregion
    }

    public sealed record ObjectTransform : EnvironmentData
    {
        #region Properties
        public float Value { get; init; }
        #endregion
    }

    public sealed record ObjectRotation : EnvironmentData
    {
        #region Properties
        public float Value { get; init; }
        #endregion
    }

    public sealed record ObjectOscillator : EnvironmentData
    {
        #region Properties
        public float PhaseRate { get; init; }
        public float Amplitude { get; init; }
        #endregion
    }

    public sealed record ObjectRGBColor : EnvironmentData
    {
        #region Properties
        public EnvironmentColor Color { get; init; }
        #endregion
    }

    public sealed record ObjectRGBAColor : EnvironmentData
    {
        #region Properties
        public EnvironmentColor Color { get; init; }
        #endregion
    }

    public sealed record ObjectRGBColorPair : EnvironmentData
    {
        #region Properties
        public EnvironmentColor Color0 { get; init; }
        public EnvironmentColor Color1 { get; init; }
        #endregion
    }
}

public sealed partial record EnvironmentFile
{
    private static EnvironmentData? ReadValues(
        AssetBuffer buffer,
        int origin,
        EnvironmentKind kind
    ) =>
        kind switch
        {
            EnvironmentKind.GlobalLighting => ReadGlobalLighting(buffer, origin),
            EnvironmentKind.FakeSpecular => ReadFakeSpecular(buffer, origin),
            EnvironmentKind.Cloud => ReadCloud(buffer, origin),
            EnvironmentKind.Rain => ReadPrecipitation(buffer, origin),
            EnvironmentKind.Snow => ReadPrecipitation(buffer, origin),
            EnvironmentKind.Dust => ReadPrecipitation(buffer, origin),
            EnvironmentKind.Wind => ReadWind(buffer, origin),
            EnvironmentKind.LightShaft => ReadLightShaft(buffer, origin),
            EnvironmentKind.Wetness => ReadWetness(buffer, origin),
            EnvironmentKind.ToneMapping => ReadToneMapping(buffer, origin),
            EnvironmentKind.ColorFilter => ReadColorFilter(buffer, origin),
            EnvironmentKind.Effect => ReadEffect(buffer, origin),
            EnvironmentKind.Starfield => ReadStarfield(buffer, origin),
            EnvironmentKind.VerticalFog => ReadVerticalFog(buffer, origin),
            EnvironmentKind.Unknown => ReadUnknown(buffer, origin),
            EnvironmentKind.AmbientSoundPaths => ReadAmbientSoundPaths(buffer, origin),
            EnvironmentKind.AmbientSoundFlags => ReadAmbientSoundFlags(buffer, origin),
            EnvironmentKind.ObjectVisibility => ReadObjectVisibility(buffer, origin),
            EnvironmentKind.ObjectTransform => ReadObjectTransform(buffer, origin),
            EnvironmentKind.ObjectRotation => ReadObjectRotation(buffer, origin),
            EnvironmentKind.ObjectOscillator => ReadObjectOscillator(buffer, origin),
            EnvironmentKind.ObjectRGBColor => ReadObjectRGBColor(buffer, origin),
            EnvironmentKind.ObjectRGBAColor => ReadObjectRGBAColor(buffer, origin),
            EnvironmentKind.ObjectRGBColorPair => ReadObjectRGBColorPair(buffer, origin),
            _ => null,
        };

    private static EnvironmentColor ReadRgba(AssetBuffer buffer, int origin, int field)
    {
        int position = checked(origin + buffer.ReadInt32(origin + field));
        return new(buffer.ReadUInt32(position), buffer.ReadSingle(position + 4));
    }

    private static string[] ReadPaths(AssetBuffer buffer, int origin, int field)
    {
        int table = checked(origin + buffer.ReadInt32(origin + field));
        return buffer.Rows(
            table,
            buffer.ReadInt32(origin + field + 4),
            4,
            offset => buffer.Text(checked(table + buffer.ReadInt32(offset)))
        );
    }

    private static EnvironmentData.GlobalLighting ReadGlobalLighting(AssetBuffer buffer, int origin)
    {
        bool extended = origin <= buffer.Length - 48 && buffer.Tag(origin + 44) == "007V";
        buffer.Check(origin, extended ? 52 : 44);
        return new()
        {
            SunlightColor = ReadRgba(buffer, origin, 4),
            AmbientLightScale = buffer.ReadSingle(origin + 8),
            AmbientLightSaturation = buffer.ReadSingle(origin + 12),
            AmbientAttenuation = buffer.ReadSingle(origin + 16),
            ExtraAmbientColor = ReadRgba(buffer, origin, 20),
            MoonlightColor = ReadRgba(buffer, origin, 24),
            ExtraAmbientColorWeight = buffer.ReadSingle(origin + 28),
            ExtraParam = buffer.ReadSingle(origin + 32),
            Parameter0 = buffer.ReadSingle(origin + 36),
            Parameter1 = buffer.ReadSingle(origin + 40),
            HueShift = extended ? buffer.ReadSingle(origin + 48) : null,
        };
    }

    private static EnvironmentData.FakeSpecular ReadFakeSpecular(AssetBuffer buffer, int origin)
    {
        buffer.Check(origin, 32);
        return new()
        {
            Color0 = ReadRgba(buffer, origin, 4),
            Color1 = ReadRgba(buffer, origin, 8),
            Color2 = ReadRgba(buffer, origin, 12),
            Elevation0Degrees = buffer.ReadSingle(origin + 16),
            Elevation1Degrees = buffer.ReadSingle(origin + 20),
            Elevation2Degrees = buffer.ReadSingle(origin + 24),
            RotationDegrees = buffer.ReadSingle(origin + 28),
        };
    }

    private static EnvironmentData.Cloud ReadCloud(AssetBuffer buffer, int origin)
    {
        buffer.Check(origin, 28);
        return new()
        {
            MainCloud = buffer.ReadUInt32(origin + 4),
            AltCloud = buffer.ReadUInt32(origin + 8),
            MainIntensity = buffer.ReadSingle(origin + 12),
            AltIntensity = buffer.ReadSingle(origin + 16),
            DiffuseColor = ReadRgba(buffer, origin, 20),
            AmbientColor = ReadRgba(buffer, origin, 24),
        };
    }

    private static EnvironmentData.Precipitation ReadPrecipitation(AssetBuffer buffer, int origin)
    {
        buffer.Check(origin, 40);
        return new()
        {
            Density = buffer.ReadSingle(origin + 4),
            Weight = buffer.ReadSingle(origin + 8),
            OscillationSpread = buffer.ReadSingle(origin + 12),
            OscillationFrequency = buffer.ReadSingle(origin + 16),
            DistanceResponseProfile = buffer.ReadSingle(origin + 20),
            ExtraParam = buffer.ReadSingle(origin + 24),
            ModulationRate = buffer.ReadSingle(origin + 28),
            Color = ReadRgba(buffer, origin, 32),
            Flags = buffer.ReadUInt32(origin + 36),
        };
    }

    private static EnvironmentData.Wind ReadWind(AssetBuffer buffer, int origin)
    {
        bool extended = origin <= buffer.Length - 20 && buffer.Tag(origin + 16) == "007V";
        buffer.Check(origin, extended ? 44 : 16);
        return new()
        {
            Layer0AzimuthDegrees = buffer.ReadSingle(origin + 4),
            Unknown = buffer.ReadSingle(origin + 8),
            Layer0MaxStrength = buffer.ReadSingle(origin + 12),
            Layer1AzimuthDegrees = extended ? buffer.ReadSingle(origin + 20) : null,
            Layer0Wavelength = extended ? buffer.ReadSingle(origin + 24) : null,
            Layer1MaxStrength = extended ? buffer.ReadSingle(origin + 28) : null,
            Layer1Wavelength = extended ? buffer.ReadSingle(origin + 32) : null,
            Layer0MinStrength = extended ? buffer.ReadSingle(origin + 36) : null,
            Layer1MinStrength = extended ? buffer.ReadSingle(origin + 40) : null,
        };
    }

    private static EnvironmentData.LightShaft ReadLightShaft(AssetBuffer buffer, int origin)
    {
        buffer.Check(origin, 24);
        return new()
        {
            Unknown = buffer.ReadUInt32(origin + 4),
            Color0 = ReadRgba(buffer, origin, 8),
            RadianceColor = ReadRgba(buffer, origin, 12),
            Scale = buffer.ReadSingle(origin + 16),
            SomeParam = buffer.ReadSingle(origin + 20),
        };
    }

    private static EnvironmentData.Wetness ReadWetness(AssetBuffer buffer, int origin)
    {
        buffer.Check(origin, 20);
        return new()
        {
            Unknown = buffer.ReadSingle(origin + 4),
            WorldWetnessParameter1 = buffer.ReadSingle(origin + 8),
            WorldWetnessParameter0 = buffer.ReadSingle(origin + 12),
            CharacterWetness = buffer.ReadSingle(origin + 16),
        };
    }

    private static EnvironmentData.ToneMapping ReadToneMapping(AssetBuffer buffer, int origin)
    {
        buffer.Check(origin, 28);
        return new()
        {
            AdaptationRate = buffer.ReadSingle(origin + 4),
            AdaptedLuminanceParameterW = buffer.ReadSingle(origin + 8),
            AdaptedLuminanceParameterX = buffer.ReadSingle(origin + 12),
            AdaptedLuminanceParameterY = buffer.ReadSingle(origin + 16),
            ToneMapParameterY = buffer.ReadSingle(origin + 20),
            ToneMapParameterX = buffer.ReadSingle(origin + 24),
        };
    }

    private static EnvironmentData.ColorFilter ReadColorFilter(AssetBuffer buffer, int origin)
    {
        bool extended = origin <= buffer.Length - 56 && buffer.Tag(origin + 52) == "007V";
        buffer.Check(origin, extended ? 76 : 52);
        return new()
        {
            Hue = buffer.ReadSingle(origin + 4),
            Saturation = buffer.ReadSingle(origin + 8),
            Brightness = buffer.ReadSingle(origin + 12),
            Contrast = buffer.ReadSingle(origin + 16),
            FilterColor = ReadRgba(buffer, origin, 20),
            FilterIntensity = buffer.ReadSingle(origin + 24),
            Sepia = buffer.ReadSingle(origin + 28),
            Grayscale = buffer.ReadSingle(origin + 32),
            Negative = buffer.ReadSingle(origin + 36),
            LutInputBlackPoint = buffer.ReadSingle(origin + 40),
            LutInputWhitePoint = buffer.ReadSingle(origin + 44),
            AlternateCurveLayout = buffer.ReadByte(origin + 48) != 0,
            DarkFilterSaturation = extended ? buffer.ReadSingle(origin + 56) : null,
            DarkFilterParameterX = extended ? buffer.ReadSingle(origin + 60) : null,
            DarkFilterParameterY = extended ? buffer.ReadSingle(origin + 64) : null,
            DarkFilterTintAmountAndParameterZ = extended ? buffer.ReadSingle(origin + 68) : null,
            DarkFilterTintColor = extended ? ReadRgba(buffer, origin, 72) : null,
        };
    }

    private static EnvironmentData.Effect ReadEffect(AssetBuffer buffer, int origin)
    {
        buffer.Check(origin, 48);
        return new()
        {
            Paths = ReadPaths(buffer, origin, 4),
            BackgroundTintColor = ReadRgba(buffer, origin, 12),
            ForegroundTintColor = ReadRgba(buffer, origin, 16),
            ForegroundEffectType = buffer.ReadByte(origin + 20),
            EffectTransitionSeconds = buffer.ReadSingle(origin + 24),
            UnknownRgbaColor = ReadRgba(buffer, origin, 28),
            ThunderColor = ReadRgba(buffer, origin, 32),
            ThunderInterval = buffer.ReadSingle(origin + 36),
            BackgroundIntensity = buffer.ReadSingle(origin + 40),
            ForegroundIntensity = buffer.ReadSingle(origin + 44),
        };
    }

    private static EnvironmentData.Starfield ReadStarfield(AssetBuffer buffer, int origin)
    {
        buffer.Check(origin, 32);
        return new()
        {
            AIntensity = buffer.ReadSingle(origin + 4),
            BIntensity = buffer.ReadSingle(origin + 8),
            CIntensity = buffer.ReadSingle(origin + 12),
            Unknown = buffer.ReadSingle(origin + 16),
            MoonColor = ReadRgba(buffer, origin, 20),
            Unknown2 = buffer.ReadSingle(origin + 24),
            ProceduralStarIntensity = buffer.ReadSingle(origin + 28),
        };
    }

    private static EnvironmentData.VerticalFog ReadVerticalFog(AssetBuffer buffer, int origin)
    {
        bool extended = origin <= buffer.Length - 36 && buffer.Tag(origin + 32) == "007V";
        buffer.Check(origin, extended ? 88 : 32);
        return new()
        {
            FogColor = ReadRgba(buffer, origin, 4),
            FogStartDistance = buffer.ReadSingle(origin + 8),
            FogIntensity0 = buffer.ReadSingle(origin + 12),
            FogFadeDistance = buffer.ReadSingle(origin + 16),
            FogIntensity1 = buffer.ReadSingle(origin + 20),
            FogParameter = buffer.ReadSingle(origin + 24),
            FogBlend = buffer.ReadSingle(origin + 28),
            FogDensityPercent = extended ? buffer.ReadSingle(origin + 36) : null,
            ExpFogHeight = extended ? buffer.ReadSingle(origin + 40) : null,
            FogHeightFalloff = extended ? buffer.ReadSingle(origin + 44) : null,
            StartDistance = extended ? buffer.ReadSingle(origin + 48) : null,
            FogMinOpacity = extended ? buffer.ReadSingle(origin + 52) : null,
            FogDensity2Percent = extended ? buffer.ReadSingle(origin + 56) : null,
            ExpFogHeight2Delta = extended ? buffer.ReadSingle(origin + 60) : null,
            FogHeightFalloff2 = extended ? buffer.ReadSingle(origin + 64) : null,
            DirectionalInscatteringStartDistance = extended ? buffer.ReadSingle(origin + 68) : null,
            DirectionalInscatteringColorIntensity = extended
                ? buffer.ReadSingle(origin + 72)
                : null,
            DirectionalInscatteringExponent = extended ? buffer.ReadSingle(origin + 76) : null,
            DirectionalInscatteringColor = extended ? ReadRgba(buffer, origin, 80) : null,
            UseHeightFogUpdate = extended ? buffer.ReadByte(origin + 84) : null,
        };
    }

    private static EnvironmentData.Unknown14 ReadUnknown(AssetBuffer buffer, int origin)
    {
        buffer.Check(origin, 36);
        return new()
        {
            Scalar0 = buffer.ReadSingle(origin + 4),
            Scalar1 = buffer.ReadSingle(origin + 8),
            Scalar2 = buffer.ReadSingle(origin + 12),
            Scalar3 = buffer.ReadSingle(origin + 16),
            Scalar4 = buffer.ReadSingle(origin + 20),
            Scalar5 = buffer.ReadSingle(origin + 24),
            Scalar6 = buffer.ReadSingle(origin + 28),
            Scalar7 = buffer.ReadSingle(origin + 32),
        };
    }

    private static EnvironmentData.AmbientSoundPaths ReadAmbientSoundPaths(
        AssetBuffer buffer,
        int origin
    )
    {
        buffer.Check(origin, 12);
        return new() { Paths = ReadPaths(buffer, origin, 4) };
    }

    private static EnvironmentData.AmbientSoundFlags ReadAmbientSoundFlags(
        AssetBuffer buffer,
        int origin
    )
    {
        buffer.Check(origin, 8);
        return new()
        {
            AmbientSetting0Enabled = buffer.ReadByte(origin + 4) != 0,
            AmbientSetting1Enabled = buffer.ReadByte(origin + 5) != 0,
        };
    }

    private static EnvironmentData.ObjectVisibility ReadObjectVisibility(
        AssetBuffer buffer,
        int origin
    )
    {
        buffer.Check(origin, 8);
        return new()
        {
            TransitionDurationCentiseconds = buffer.ReadUInt16(origin + 4),
            Visible = buffer.ReadByte(origin + 6) != 0,
        };
    }

    private static EnvironmentData.ObjectTransform ReadObjectTransform(
        AssetBuffer buffer,
        int origin
    )
    {
        buffer.Check(origin, 8);
        return new() { Value = buffer.ReadSingle(origin + 4) };
    }

    private static EnvironmentData.ObjectRotation ReadObjectRotation(AssetBuffer buffer, int origin)
    {
        buffer.Check(origin, 8);
        return new() { Value = buffer.ReadSingle(origin + 4) };
    }

    private static EnvironmentData.ObjectOscillator ReadObjectOscillator(
        AssetBuffer buffer,
        int origin
    )
    {
        buffer.Check(origin, 12);
        return new()
        {
            PhaseRate = buffer.ReadSingle(origin + 4),
            Amplitude = buffer.ReadSingle(origin + 8),
        };
    }

    private static EnvironmentData.ObjectRGBColor ReadObjectRGBColor(AssetBuffer buffer, int origin)
    {
        buffer.Check(origin, 8);
        return new() { Color = ReadRgba(buffer, origin, 4) };
    }

    private static EnvironmentData.ObjectRGBAColor ReadObjectRGBAColor(
        AssetBuffer buffer,
        int origin
    )
    {
        buffer.Check(origin, 8);
        return new() { Color = ReadRgba(buffer, origin, 4) };
    }

    private static EnvironmentData.ObjectRGBColorPair ReadObjectRGBColorPair(
        AssetBuffer buffer,
        int origin
    )
    {
        buffer.Check(origin, 12);
        return new() { Color0 = ReadRgba(buffer, origin, 4), Color1 = ReadRgba(buffer, origin, 8) };
    }
}
