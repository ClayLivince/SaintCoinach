#nullable enable
using System;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Text;

namespace SaintCoinach.Inspection;

public sealed record ZoneEnvironment(string Path, int Index, int Location, string Sound);

public sealed record LvbFile(
    string Background,
    string Visibility,
    string Culling,
    ZoneEnvironment[] Environments
)
{
    public static LvbFile Read(ReadOnlyMemory<byte> data)
    {
        var reader = new AssetBuffer(data);
        int body = reader.LayerSection().Body;
        int relative = reader.ReadInt32(body + 8);
        if (relative <= 0)
            throw new InvalidDataException("Missing scene settings");
        return ReadSettings(reader, checked(body + relative));
    }

    internal static LvbFile ReadSettings(AssetBuffer reader, int g)
    {
        string Path(int offset, int field)
        {
            int relative = reader.ReadInt32(offset + field);
            return relative == 0 ? "" : reader.Text(checked(offset + relative));
        }
        return new(
            Path(g, 4),
            Path(g, 20),
            Path(g, 52),
            reader.Rows(
                g + reader.ReadInt32(g + 8),
                reader.ReadInt32(g + 12),
                24,
                offset => new ZoneEnvironment(
                    Path(offset, 0),
                    reader.ReadInt32(offset + 4),
                    reader.ReadInt32(offset + 8),
                    Path(offset, 12)
                )
            )
        );
    }
}

public sealed record ZoneEntry(
    uint Instance,
    uint Members,
    float? Visibility,
    Vector3? Min,
    Vector3? Max
);

public readonly record struct WaterFog(
    float VerticalFadeUpper,
    float VerticalFadeLower,
    float VerticalAttenuationStrength
);

public sealed record WaterSettings(
    float Surface,
    float DepthStart,
    float DepthRange,
    Vector3 ShallowFog,
    Vector3 DeepFog,
    float FadeStart,
    float FadeRange,
    Vector2 UV,
    float Scroll,
    float Intensity,
    float SunSize,
    float SunFade,
    float Lighting,
    uint Unknown
)
{
    #region Properties

    public WaterFog Shallow => new(ShallowFog.X, ShallowFog.Y, ShallowFog.Z);
    public WaterFog Deep => new(DeepFog.X, DeepFog.Y, DeepFog.Z);

    #endregion
}

public sealed record ZoneGroup(int Version, ZoneEntry[] Entries, WaterSettings? Water)
{
    public static ZoneGroup[] Read(ReadOnlyMemory<byte> data) => ZoneGroupFile.Read(data).Rows;
}

public sealed record AmbientSample(float? Seconds, float[] Coefficients);

public sealed record AmbientTrack(int Id, ReadOnlyMemory<AmbientSample> Samples);

public sealed record AmbFile(ushort Version, float[] Visibility, AmbientTrack[] Tracks)
{
    public ushort? SkyUnknown { get; init; }

    public static AmbFile Read(ReadOnlyMemory<byte> data)
    {
        var reader = new AssetBuffer(data);
        if (reader.Tag(0) != "AMB\0")
            throw new InvalidDataException("Invalid AMB");
        float[] Light(int offset) => reader.Rows(offset, 27, 4, reader.ReadSingle);
        if (reader.ReadUInt16(6) == 256)
        {
            var samples = reader.Rows(
                16 + 8 * reader.ReadUInt16(10),
                reader.ReadInt32(12),
                108,
                offset => new AmbientSample(null, Light(offset))
            );
            return new(
                reader.ReadUInt16(4),
                [],
                reader.Rows(
                    16,
                    reader.ReadUInt16(10),
                    8,
                    offset =>
                    {
                        int start = reader.ReadInt32(offset + 4),
                            n = reader.ReadUInt16(offset + 2);
                        if (start < 0 || start > samples.Length - n)
                            throw new InvalidDataException("Invalid sky range");
                        return new AmbientTrack(
                            reader.ReadUInt16(offset),
                            samples.AsMemory(start, n)
                        );
                    }
                )
            )
            {
                SkyUnknown = reader.ReadUInt16(8),
            };
        }
        if (reader.ReadUInt16(6) != 0)
            throw new InvalidDataException("Unknown AMB variant");
        int pos = 172;
        return new(
            reader.ReadUInt16(4),
            reader.Rows(8, 9, 4, reader.ReadSingle),
            reader.Rows(
                44,
                32,
                4,
                offset =>
                {
                    var keys = reader.Rows(
                        pos,
                        reader.ReadInt32(offset),
                        112,
                        recordOffset => new AmbientSample(
                            reader.ReadSingle(recordOffset + 108),
                            Light(recordOffset)
                        )
                    );
                    pos += 112 * keys.Length;
                    return new AmbientTrack((offset - 44) / 4, keys);
                }
            )
        );
    }
}

public sealed record GrassCell(Vector3 Center, float Radius, byte Detail, byte X, byte Y, byte Z)
{
    public string FileName =>
        $"{X:D3}_{Y:D3}_{Z:D3}_{(Detail switch { 0 => "h", 1 => "m", 2 => "l", _ => "unknown" })}.ggd";
}

public sealed record GzdFile(
    uint Version,
    byte Capacity,
    string[] Colors,
    Vector3? Layers,
    string[] Models,
    GrassCell[] Cells
)
{
    #region Properties

    public ushort HighCount { get; init; }
    public ushort MediumCount { get; init; }
    public ReadOnlyMemory<GrassCell> High => Cells.AsMemory(0, HighCount);
    public ReadOnlyMemory<GrassCell> Medium => Cells.AsMemory(HighCount, MediumCount);
    public ReadOnlyMemory<GrassCell> Low => Cells.AsMemory(HighCount + MediumCount);

    #endregion

    public static GzdFile Read(ReadOnlyMemory<byte> data)
    {
        var reader = new AssetBuffer(data);
        if (reader.Tag(0) != "dzg\0")
            throw new InvalidDataException("Invalid GZD");
        string Path(int offset, int n)
        {
            var bytes = data.Span.Slice(offset, n);
            int end = bytes.IndexOf((byte)0);
            return Encoding.UTF8.GetString(end < 0 ? bytes : bytes[..end]);
        }
        uint version = reader.ReadUInt32(4);
        var colors = reader.Rows(16, version >= 0x02000500 ? 3 : 2, 32, offset => Path(offset, 32));
        int start = 16 + 32 * colors.Length;
        Vector3? layers = version >= 0x02000600 ? reader.ReadVector3(start) : null;
        if (layers != null)
            start += 12;
        var models = reader.Rows(start, reader.ReadByte(15), 256, offset => Path(offset, 256));
        return new(
            version,
            reader.ReadByte(14),
            colors,
            layers,
            models,
            reader.Rows(
                start + models.Length * 256,
                reader.ReadUInt16(8) + reader.ReadUInt16(10) + reader.ReadUInt16(12),
                20,
                offset => new GrassCell(
                    reader.ReadVector3(offset),
                    reader.ReadSingle(offset + 12),
                    reader.ReadByte(offset + 16),
                    reader.ReadByte(offset + 19),
                    reader.ReadByte(offset + 18),
                    reader.ReadByte(offset + 17)
                )
            )
        )
        {
            HighCount = reader.ReadUInt16(8),
            MediumCount = reader.ReadUInt16(10),
        };
    }
}

public readonly record struct GrassPlacement(
    Vector3 Position,
    Quaternion Rotation,
    float ScaleY,
    float ScaleXZ,
    float Wind,
    float Wetness,
    byte Profile,
    byte UnknownA,
    byte UnknownB,
    byte UnknownC
);

public sealed record GrassChunk(
    Vector3 Min,
    Vector3 Max,
    ushort[] Counts,
    GrassPlacement[] Placements
);

public sealed record GgdFile(
    uint Version,
    Vector3 Origin,
    Vector3 OffsetMin,
    Vector3 OffsetMax,
    Vector3 YawMin,
    Vector3 YawMax,
    byte[] Bend,
    byte[] Gain,
    GrassChunk[] Chunks
)
{
    public ushort UnknownA { get; init; }

    public static GgdFile Read(ReadOnlyMemory<byte> data)
    {
        var reader = new AssetBuffer(data);
        if (reader.Tag(0) != " dgg" || reader.ReadUInt16(8) > 8)
            throw new InvalidDataException("Invalid GGD");
        float ReadHalf(int offset) =>
            (float)BitConverter.UInt16BitsToHalf(reader.ReadUInt16(offset));
        Vector3 ReadHalfVector3(int offset) =>
            new(ReadHalf(offset), ReadHalf(offset + 2), ReadHalf(offset + 4));
        uint version = reader.ReadUInt32(4);
        bool aligned = version >= 0x02000500;
        return new(
            version,
            reader.ReadVector3(68),
            ReadHalfVector3(44),
            ReadHalfVector3(50),
            ReadHalfVector3(56),
            ReadHalfVector3(62),
            aligned ? reader.Rows(80, 8, 1, reader.ReadByte) : [],
            aligned ? reader.Rows(88, 8, 1, reader.ReadByte) : [],
            reader.Rows(
                12,
                reader.ReadUInt16(8),
                4,
                recordOffset =>
                {
                    int offset = reader.ReadInt32(recordOffset);
                    if (reader.Tag(offset) != "dgs\0")
                        throw new InvalidDataException("Invalid grass chunk");
                    var counts = reader.Rows(offset + 28, 36, 2, reader.ReadUInt16);
                    return new GrassChunk(
                        reader.ReadVector3(offset + 4),
                        reader.ReadVector3(offset + 16),
                        counts,
                        reader.Rows(
                            offset + 100,
                            counts.Sum(x => (int)x),
                            26,
                            k => new GrassPlacement(
                                ReadHalfVector3(k),
                                new(
                                    ReadHalf(k + 6),
                                    ReadHalf(k + 8),
                                    ReadHalf(k + 10),
                                    ReadHalf(k + 12)
                                ),
                                ReadHalf(k + 14),
                                ReadHalf(k + 16),
                                ReadHalf(k + 18),
                                ReadHalf(k + 20),
                                reader.ReadByte(k + 22),
                                reader.ReadByte(k + 23),
                                reader.ReadByte(k + 24),
                                reader.ReadByte(k + 25)
                            )
                        )
                    );
                }
            )
        )
        {
            UnknownA = reader.ReadUInt16(10),
        };
    }
}

public readonly record struct TerrainPlate(short X, short Z);

public sealed record TeraFile(
    uint Version,
    uint PlateSize,
    float ClipDistance,
    float EdgeBias,
    uint SamplerBias,
    TerrainPlate[] Plates
)
{
    public Vector2 Position(TerrainPlate plate) =>
        new(PlateSize * (plate.X + .5f), PlateSize * (plate.Z + .5f));

    public static TeraFile Read(ReadOnlyMemory<byte> data)
    {
        var reader = new AssetBuffer(data);
        return new(
            reader.ReadUInt32(0),
            reader.ReadUInt32(8),
            reader.ReadSingle(12),
            reader.ReadSingle(16),
            reader.ReadUInt32(20),
            reader.Rows(
                52,
                reader.ReadInt32(4),
                4,
                recordOffset => new TerrainPlate(
                    reader.ReadInt16(recordOffset),
                    reader.ReadInt16(recordOffset + 2)
                )
            )
        );
    }
}

public sealed record ZoneGroupFile(ZoneGroup[] Rows)
{
    public static ZoneGroupFile Read(ReadOnlyMemory<byte> data) => new(ReadRows(data));

    private static ZoneGroup[] ReadRows(ReadOnlyMemory<byte> data)
    {
        var reader = new AssetBuffer(data);
        string tag = reader.Tag(0);
        if (tag is not ("SVB1" or "LCB1" or "UWB1"))
            throw new InvalidDataException("Invalid zone group");
        int next = 12;
        return reader.Rows(
            12,
            reader.ReadInt32(8),
            20,
            _ =>
            {
                if (reader.Tag(next) != tag[..2] + "C1")
                    throw new InvalidDataException("Unexpected zone section");
                int offset = next + 8;
                if (tag == "UWB1")
                {
                    next = offset + 80;
                    return new ZoneGroup(
                        reader.ReadInt32(offset),
                        [],
                        new(
                            reader.ReadSingle(offset + 4),
                            reader.ReadSingle(offset + 8),
                            reader.ReadSingle(offset + 12),
                            reader.ReadVector3(offset + 16),
                            reader.ReadVector3(offset + 28),
                            reader.ReadSingle(offset + 40),
                            reader.ReadSingle(offset + 44),
                            new(reader.ReadSingle(offset + 48), reader.ReadSingle(offset + 52)),
                            reader.ReadSingle(offset + 56),
                            reader.ReadSingle(offset + 60),
                            reader.ReadSingle(offset + 64),
                            reader.ReadSingle(offset + 68),
                            reader.ReadSingle(offset + 72),
                            reader.ReadUInt32(offset + 76)
                        )
                    );
                }
                int table = offset + reader.ReadInt32(offset + 4),
                    stride = tag == "SVB1" ? 12 : 32;
                if (table < offset + 12)
                    throw new InvalidDataException("Invalid zone entry offset");
                var rows = reader.Rows(
                    table,
                    reader.ReadInt32(offset + 8),
                    stride,
                    recordOffset =>
                        tag == "SVB1"
                            ? new ZoneEntry(
                                reader.ReadUInt32(recordOffset),
                                reader.ReadUInt32(recordOffset + 4),
                                reader.ReadSingle(recordOffset + 8),
                                null,
                                null
                            )
                            : new ZoneEntry(
                                reader.ReadUInt32(recordOffset),
                                reader.ReadUInt32(recordOffset + 4),
                                null,
                                reader.ReadVector3(recordOffset + 8),
                                reader.ReadVector3(recordOffset + 20)
                            )
                );
                next = table + stride * rows.Length;
                return new ZoneGroup(reader.ReadInt32(offset), rows, null);
            }
        );
    }
}
