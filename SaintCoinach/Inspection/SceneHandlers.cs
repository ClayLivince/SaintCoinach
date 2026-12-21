#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Numerics;

namespace SaintCoinach.Inspection;

public readonly record struct SceneColor(
    byte Red,
    byte Green,
    byte Blue,
    byte Alpha,
    float Intensity
);

public readonly record struct GlowLane(
    bool Active,
    bool Tints,
    SceneColor From,
    SceneColor To,
    uint Period
);

public sealed record SceneGlow(uint[] Instances, GlowLane Surface, GlowLane Light);

public readonly record struct SceneSpin(uint Instance, uint Axis, float Period);

public sealed record SceneAnimation(
    uint[] Instances,
    SceneLane Translation,
    SceneLane Rotation,
    SceneLane Scale
);

public readonly record struct SceneLane(
    bool Active,
    Vector4 Amount,
    uint Period,
    uint Delay,
    uint Curve,
    uint Wrap
)
{
    internal Vector3 At(float tick, bool scale = false)
    {
        var start = scale ? Vector3.One : Vector3.Zero;
        if (!Active)
            return start;
        float t = Math.Max(tick - Delay, 0) / Math.Max(1u, Period);
        return Vector3.Lerp(
            start,
            new(Amount.X, Amount.Y, Amount.Z),
            Wrap == 0 ? t % 1 : 1 - Math.Abs(t % 2 - 1)
        );
    }
}

// Inferred from SCN1 instance and sound references. Keep mode and trailing words
// numeric until playback semantics are verified against the game.
public enum DoorMotion : uint
{
    Swing,
    Slide,
    Lift,
}

public sealed record SceneDoor(
    int Offset,
    byte PanelA,
    byte PanelB,
    DoorMotion Mode,
    float DurationTicks,
    float AngleRadians,
    float Travel,
    byte OpenSound,
    byte CloseSound,
    uint Value40,
    uint Value44
);

public sealed record SceneHandlers(
    SceneSpin[] Spins,
    SceneAnimation[] Animations,
    SceneGlow[] Glows,
    (int Kind, int Offset)[] Other,
    string[] Diagnostics
)
{
    #region Properties

    public SceneDoor[] Doors { get; init; } = [];
    public ReadOnlyMemory<byte> LegacyBlock { get; init; }

    #endregion

    public static SceneHandlers Read(ReadOnlyMemory<byte> data)
    {
        var reader = new AssetBuffer(data);
        int body = reader.LayerSection().Body;
        int offset = reader.Tag(0) == "LGB1" ? 0 : reader.ReadInt32(body + 32);
        if (offset <= 0)
            return new([], [], [], [], []);
        // Some early SCN1 blocks end before the list header. Bytes beyond them
        // can be a different section (or the string pool), not a handler count.
        int start = reader.Check(checked(body + offset), 1);
        int end = reader.Length;
        for (int j = 0; j < 16; j++)
        {
            if (j is 1 or 6 or 8)
                continue;
            int next = reader.ReadInt32(body + 4 * j);
            if (next > offset && next <= reader.Length - body)
                end = Math.Min(end, body + next);
        }
        if (end - start >= 24 && data.Span.Slice(start + 20).StartsWith("bgcommon/"u8))
            end = start + 20;
        if (end - start < 44 && end < reader.Length)
            return new SceneHandlers([], [], [], [], []) { LegacyBlock = data[start..end] };
        int list = checked(start + 36),
            entries = checked(list + reader.ReadInt32(list));
        var doors = new List<SceneDoor>();
        var spins = new List<SceneSpin>();
        var animations = new List<SceneAnimation>();
        var glows = new List<SceneGlow>();
        var others = new List<(int, int)>();
        var diagnostics = new List<string>();
        SceneColor Color(int recordOffset) =>
            new(
                reader.ReadByte(recordOffset),
                reader.ReadByte(recordOffset + 1),
                reader.ReadByte(recordOffset + 2),
                reader.ReadByte(recordOffset + 3),
                reader.ReadSingle(recordOffset + 4)
            );
        GlowLane Glow(int recordOffset) =>
            new(
                reader.ReadByte(recordOffset) != 0,
                reader.ReadByte(recordOffset + 1) != 0,
                Color(recordOffset + 4),
                Color(recordOffset + 12),
                reader.ReadUInt32(recordOffset + 32)
            );
        SceneLane Lane(int recordOffset) =>
            new(
                reader.ReadInt32(recordOffset) != 0,
                new(reader.ReadVector3(recordOffset + 4), reader.ReadSingle(recordOffset + 16)),
                reader.ReadUInt32(recordOffset + 20),
                reader.ReadUInt32(recordOffset + 24),
                reader.ReadUInt32(recordOffset + 28),
                reader.ReadUInt32(recordOffset + 32)
            );
        foreach (
            int p in reader.Rows(
                entries,
                reader.ReadInt32(list + 4),
                4,
                recordOffset => checked(entries + reader.ReadInt32(recordOffset))
            )
        )
        {
            try
            {
                int Slot(int j) => checked(p + reader.ReadInt32(p + 32 + j * 4));
                uint[] Ids() =>
                    reader.Rows(
                        checked(p + reader.ReadInt32(p + 16)),
                        reader.ReadInt32(p + 20),
                        1,
                        recordOffset => (uint)reader.ReadByte(recordOffset)
                    );
                switch (reader.ReadInt32(p))
                {
                    case 1:
                        reader.Check(p, 48);
                        doors.Add(
                            new(
                                p,
                                reader.ReadByte(p + 16),
                                reader.ReadByte(p + 17),
                                (DoorMotion)reader.ReadUInt32(p + 20),
                                reader.ReadSingle(p + 24),
                                reader.ReadSingle(p + 28),
                                reader.ReadSingle(p + 32),
                                reader.ReadByte(p + 36),
                                reader.ReadByte(p + 37),
                                reader.ReadUInt32(p + 40),
                                reader.ReadUInt32(p + 44)
                            )
                        );
                        break;
                    case 2:
                        spins.Add(
                            new(
                                reader.ReadUInt32(p + 16),
                                reader.ReadUInt32(p + 20),
                                reader.ReadSingle(p + 24)
                            )
                        );
                        break;
                    case 5:
                        animations.Add(new(Ids(), Lane(Slot(0)), Lane(Slot(1)), Lane(Slot(2))));
                        break;
                    case 6:
                        glows.Add(new(Ids(), Glow(Slot(0)), Glow(Slot(1))));
                        break;
                    default:
                        others.Add((reader.ReadInt32(p), p));
                        break;
                }
            }
            catch (Exception ex) when (ex is InvalidDataException or OverflowException)
            {
                diagnostics.Add($"Handler at {p:X}   {ex.Message}");
            }
        }
        return new SceneHandlers(
            spins.ToArray(),
            animations.ToArray(),
            glows.ToArray(),
            others.ToArray(),
            diagnostics.ToArray()
        )
        {
            Doors = doors.ToArray(),
        };
    }
}
