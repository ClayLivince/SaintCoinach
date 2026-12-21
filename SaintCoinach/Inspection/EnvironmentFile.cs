#nullable enable
using System;
using System.IO;

namespace SaintCoinach.Inspection;

public readonly record struct EnvironmentColor(uint Rgba, float Intensity);

public sealed record EnvironmentKey(int Offset, float Time, EnvironmentData? Values);

public sealed record EnvironmentSet(EnvironmentKind Kind, EnvironmentKey[] Keys)
{
    public string Name =>
        Kind switch
        {
            EnvironmentKind.GlobalLighting => "Global lighting",
            EnvironmentKind.FakeSpecular => "Fake specular",
            EnvironmentKind.Cloud => "Cloud",
            EnvironmentKind.Rain => "Rain",
            EnvironmentKind.Snow => "Snow",
            EnvironmentKind.Dust => "Dust",
            EnvironmentKind.Wind => "Wind",
            EnvironmentKind.LightShaft => "Light shaft",
            EnvironmentKind.Wetness => "Wetness",
            EnvironmentKind.ToneMapping => "Tone mapping",
            EnvironmentKind.ColorFilter => "Color filter",
            EnvironmentKind.Effect => "Effect",
            EnvironmentKind.Starfield => "Starfield",
            EnvironmentKind.VerticalFog => "Vertical fog",
            EnvironmentKind.Unknown => "Unknown",
            EnvironmentKind.AmbientSoundPaths => "Ambient sound paths",
            EnvironmentKind.AmbientSoundFlags => "Ambient sound flags",
            EnvironmentKind.ObjectVisibility => "Object visibility",
            EnvironmentKind.ObjectTransform => "Object transform",
            EnvironmentKind.ObjectRotation => "Object rotation",
            EnvironmentKind.ObjectOscillator => "Object oscillator",
            EnvironmentKind.ObjectRGBColor => "Object RGB color",
            EnvironmentKind.ObjectRGBAColor => "Object RGBA color",
            EnvironmentKind.ObjectRGBColorPair => "Object RGB color pair",
            _ => "Unknown",
        };
}

public sealed record WeatherProfile(
    uint Id,
    float Length,
    uint Parameter,
    float Weight,
    string Path,
    string Alternate,
    EnvironmentSet[] Sets
);

public sealed partial record EnvironmentFile(
    uint Version,
    byte[] Switches,
    WeatherProfile[] Weather
)
{
    public static EnvironmentFile Read(ReadOnlyMemory<byte> data)
    {
        var reader = new AssetBuffer(data);
        if (reader.Tag(0) is not ("ENVB" or "ESSB" or "OBSB") || reader.Tag(12) != "ENVS")
            throw new InvalidDataException("Missing ENVS section");
        return new(
            reader.ReadUInt32(20),
            reader.Rows(20 + reader.ReadInt32(32), 12, 1, reader.ReadByte),
            reader.Rows(
                20 + reader.ReadInt32(24),
                reader.ReadInt32(28),
                16,
                offset =>
                {
                    int f = offset + reader.ReadInt32(offset + 12);
                    return new WeatherProfile(
                        reader.ReadUInt32(offset + 8),
                        reader.ReadSingle(f),
                        reader.ReadUInt32(f + 4),
                        reader.ReadSingle(f + 8),
                        reader.Text(f + reader.ReadInt32(f + 12)),
                        reader.Text(f + reader.ReadInt32(f + 16)),
                        reader.Rows(
                            offset + reader.ReadInt32(offset),
                            reader.ReadInt32(offset + 4),
                            12,
                            recordOffset =>
                            {
                                var kind = (EnvironmentKind)reader.ReadUInt32(recordOffset + 8);
                                int table = recordOffset + reader.ReadInt32(recordOffset);
                                return new EnvironmentSet(
                                    kind,
                                    reader.Rows(
                                        table,
                                        reader.ReadInt32(recordOffset + 4),
                                        4,
                                        r =>
                                        {
                                            int origin = checked(table + reader.ReadInt32(r));
                                            return new EnvironmentKey(
                                                origin,
                                                reader.ReadSingle(origin),
                                                ReadValues(reader, origin, kind)
                                            );
                                        }
                                    )
                                );
                            }
                        )
                    );
                }
            )
        );
    }
}
