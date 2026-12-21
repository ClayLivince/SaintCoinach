#nullable enable
using System;
using System.Numerics;

namespace SaintCoinach.Inspection;

public readonly record struct MakeColor(byte R, byte G, byte B, byte A);

public sealed record MakePalettes(
    MakeColor[] Eyes,
    MakeColor[] Highlights,
    MakeColor[] Lips,
    MakeColor[] Features,
    MakeColor[] FacePaint,
    MakeColor[] UnusedEyesA,
    MakeColor[] UnusedEyesB,
    MakeColor[] UnusedEyesC,
    MakeColor[] UnusedFeatures
);

public sealed record ClanColors(
    MakeColor[] Skin,
    MakeColor[] Hair,
    MakeColor[] Sheen,
    MakeColor[] InterfaceSkin,
    MakeColor[] InterfaceHair
);

public readonly record struct MakeScale(
    Vector2 MaleHeight,
    Vector2 MaleTail,
    Vector2 FemaleHeight,
    Vector2 FemaleTail,
    Vector3 BustMin,
    Vector3 BustMax
);

public sealed record CmpFile(
    MakePalettes Model,
    MakePalettes Interface,
    ClanColors[] Clans,
    MakeScale[] Scales
)
{
    public MakeScale? Scale(int tribe) =>
        tribe is >= 1 and <= 16 ? Scales[(tribe - 1) / 2 * 10 + (tribe - 1) % 2] : null;

    public ClanColors? Clan(int tribe, int gender) =>
        tribe is >= 1 and <= 16 && gender is 0 or 1 ? Clans[(tribe - 1) * 2 + gender] : null;

    public static CmpFile Read(ReadOnlyMemory<byte> bytes)
    {
        var reader = new AssetBuffer(bytes);
        reader.Check(0, 178 * 1024 + 80 * 56);
        MakeColor[] Colors(int offset, int stride = 4) =>
            reader.Rows(
                offset,
                256,
                4,
                recordOffset =>
                {
                    int pos = offset + (recordOffset - offset) / 4 * stride;
                    return new MakeColor(
                        reader.ReadByte(pos),
                        reader.ReadByte(pos + 1),
                        reader.ReadByte(pos + 2),
                        reader.ReadByte(pos + 3)
                    );
                }
            );
        MakePalettes Shared(int offset) =>
            new(
                Colors(offset),
                Colors(offset + 1024),
                Colors(offset + 2048),
                Colors(offset + 3072),
                Colors(offset + 4096),
                Colors(offset + 5120),
                Colors(offset + 6144),
                Colors(offset + 7168),
                Colors(offset + 8192)
            );
        Vector2 Range(int offset) => new(reader.ReadSingle(offset), reader.ReadSingle(offset + 4));
        return new(
            Shared(0),
            Shared(9 * 1024),
            reader.Rows(
                18 * 1024,
                32,
                5120,
                offset => new ClanColors(
                    Colors(offset),
                    Colors(offset + 1024, 8),
                    Colors(offset + 1028, 8),
                    Colors(offset + 3072),
                    Colors(offset + 4096)
                )
            ),
            reader.Rows(
                178 * 1024,
                80,
                56,
                offset => new MakeScale(
                    Range(offset),
                    Range(offset + 8),
                    Range(offset + 16),
                    Range(offset + 24),
                    reader.ReadVector3(offset + 32),
                    reader.ReadVector3(offset + 44)
                )
            )
        );
    }
}
