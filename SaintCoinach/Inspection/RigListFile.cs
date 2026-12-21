#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Numerics;
using System.Text;

namespace SaintCoinach.Inspection;

// BKLB and KDLB have a further part-group level. ESLB points directly at parts.
public readonly record struct RigListPart(
    uint Model,
    ushort ModelKind,
    ushort? Group,
    uint Part,
    string Suffix,
    byte Flags,
    bool Extra
);

public sealed record RigListFile(string Identifier, RigListPart[] Parts)
{
    public static RigListFile Read(ReadOnlyMemory<byte> data)
    {
        var reader = new AssetBuffer(data);
        string id = reader.Tag(4);
        if (id is not ("BKLB" or "KDLB" or "ESLB"))
            throw new InvalidDataException("Invalid rig list");
        var t = new FlatTables(data, id);
        var parts = new List<RigListPart>();
        ushort Short(int table, int slot)
        {
            int offset = t.Field(table, slot, 2);
            return offset == 0 ? (ushort)0 : reader.ReadUInt16(offset);
        }
        void Model(int model, bool extra)
        {
            uint key = t.Id(model);
            ushort kind = Short(model, 1);
            void Part(int row, ushort? group)
            {
                int text = t.Field(row, 1),
                    flag = t.Field(row, 2, 1);
                string suffix = "";
                if (text != 0)
                {
                    int at = checked(text + reader.ReadInt32(text));
                    int length = reader.ReadInt32(at);
                    var value = reader.Slice(at + 4, length);
                    if (reader.ReadByte(at + 4 + length) != 0)
                        throw new InvalidDataException("Missing rig suffix terminator");
                    suffix = Encoding.UTF8.GetString(value.Data.Span);
                }
                parts.Add(
                    new(
                        key,
                        kind,
                        group,
                        t.Id(row),
                        suffix,
                        flag == 0 ? (byte)0 : reader.ReadByte(flag),
                        extra
                    )
                );
            }
            foreach (int row in t.Vector(model, 2))
            {
                if (id == "ESLB")
                    Part(row, null);
                else
                {
                    ushort group = Short(row, 0);
                    foreach (int part in t.Vector(row, 1))
                        Part(part, group);
                }
            }
        }
        foreach (int model in t.Vector(t.Root, 2))
            Model(model, false);
        int other = t.Field(t.Root, 3);
        if (other != 0)
            Model(checked(other + reader.ReadInt32(other)), true);
        return new(id, parts.ToArray());
    }
}

public readonly record struct SaccadeSettings(
    uint Id,
    Vector2 A,
    Vector2 B,
    Vector2 C,
    float Scalar,
    Vector2 D,
    Vector2 E,
    Vector2 F
);

public sealed record EanbFile(SaccadeSettings[] Settings)
{
    public static EanbFile Read(ReadOnlyMemory<byte> data)
    {
        var t = new FlatTables(data, "EANB");
        var reader = new AssetBuffer(data);
        var result = new List<SaccadeSettings>();
        foreach (int row in t.Vector(t.Root, 2))
        {
            Vector2 Pair(int slot)
            {
                int offset = t.Field(row, slot, 8);
                return offset == 0
                    ? default
                    : new(reader.ReadSingle(offset), reader.ReadSingle(offset + 4));
            }
            int scalar = t.Field(row, 4);
            result.Add(
                new(
                    t.Id(row),
                    Pair(1),
                    Pair(2),
                    Pair(3),
                    scalar == 0 ? 0 : reader.ReadSingle(scalar),
                    Pair(5),
                    Pair(6),
                    Pair(7)
                )
            );
        }
        return new(result.ToArray());
    }
}
