#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using SaintCoinach.Inspection;

namespace SaintCoinach.Graphics.Preview;

// Binary tagfile v3. Array-of-struct members are stored column by column.
internal sealed partial class Havok(byte[] data, int offset, int end)
{
    static AssetNode Field(string name, object value) =>
        value switch
        {
            Node obj => obj.Tree(name + " "),
            byte[] bytes => new($"{name}   {bytes.Length:N0} bytes"),
            float[] v when v.Length <= 16 => new(
                name + "   " + string.Join(", ", v.Select(a => a.ToString("G6")))
            ),
            Array a => new(
                $"{name}   [{a.Length}]",
                () => AssetNode.Pages(a.Length, i => Field($"#{i}", a.GetValue(i)!))
            ),
            _ => new($"{name}   {value}"),
        };

    record Member(string Name, int Kind, int Size, string Class);

    #region Fields

    readonly List<string> strings = ["", ""];
    readonly List<(string Name, List<Member> Fields)> types = [("", [])];
    int p = offset,
        budget = 1000000;

    #endregion

    int Take(int n)
    {
        if (n < 0 || p < 0 || p > end - n || end > data.Length)
            throw new InvalidDataException($"Invalid HKX offset {p:X}");
        p += n;
        return p - n;
    }

    int Num()
    {
        long n = 0;
        for (int shift = 0; shift < 35; shift += 7)
        {
            int x = data[Take(1)];
            n |= (long)(x & 127) << shift;
            if (x < 128)
                return unchecked((int)((n & 1) == 0 ? n >> 1 : -(n >> 1)));
        }
        throw new InvalidDataException("HKX integer");
    }

    int Count(int limit = 65536)
    {
        int n = Num();
        if (n < 0 || n > limit)
            throw new InvalidDataException("HKX count");
        return n;
    }

    string Str()
    {
        int n = Num();
        if (n == 0)
            return "";
        if (n < 0)
            return (uint)-n < strings.Count
                ? strings[-n]
                : throw new InvalidDataException("Invalid HKX string index");
        string s = Encoding.UTF8.GetString(data, Take(n), n);
        strings.Add(s);
        return s;
    }

    #region Properties

    internal AnimationContainer? Container { get; private set; }

    #endregion

    public List<Node> Read(bool inspect = false)
    {
        if (
            BitConverter.ToUInt64(data, Take(8)) != 0xd011facecab00d1eUL
            || Num() != 1
            || Num() != 3
        )
            throw new InvalidDataException("Expected Havok binary tagfile v3");
        List<Node> objects = [new("null")];
        while (true)
        {
            int tag = Num();
            if (tag == 7)
                return objects;
            if (tag == 2 && types.Count < 512)
            {
                var name = Str();
                Num();
                var fields = new List<Member>(types[Count(types.Count - 1)].Fields);
                int count = Count(256);
                while (count-- > 0)
                {
                    string key = Str();
                    int kind = Num();
                    fields.Add(
                        new(
                            key,
                            kind,
                            (kind & 64) != 0 ? Count() : 0,
                            (kind & 15) is 8 or 9 ? Str() : ""
                        )
                    );
                }
                types.Add((name, fields));
            }
            else if (tag is 3 or 4 && objects.Count < 16384)
            {
                var obj = Structs(Count(types.Count - 1), 1, 0, inspect)[0];
                if (obj is AnimationContainer container)
                    Container ??= container;
                if (tag == 4)
                    objects.Add(obj);
            }
            else
                throw new InvalidDataException($"HKX record {tag} at {p:X}");
        }
    }

    Node[] Structs(int index, int n, int depth, bool inspect)
    {
        if (index <= 0 || index >= types.Count)
            throw new InvalidDataException("Invalid HKX class");
        var (type, fields) = types[index];
        if (depth > 16 || (budget -= n) < 0)
            throw new InvalidDataException("HKX nesting");
        int mask = Take((fields.Count + 7) / 8);
        var rows = new Node[n];
        for (int j = 0; j < n; j++)
            rows[j] = CreateNode(type);
        for (int i = 0; i < fields.Count; i++)
        {
            if ((data[mask + i / 8] & (1 << (i % 8))) == 0)
                continue;
            var field = fields[i];
            if ((budget -= n) < 0)
                throw new InvalidDataException("HKX fields");
            if (depth > 0 && field.Kind == 2 && n > 1)
                Num(); // Packed integer columns include a width marker.
            foreach (var obj in rows)
            {
                int kind = field.Kind & 15;
                bool array = (field.Kind & 16) != 0;
                int len = array ? Count(48 << 20) : field.Size;
                if (array && kind == 1)
                {
                    obj.Set(field.Name, data.AsSpan(Take(len), len).ToArray(), inspect);
                    continue;
                }
                if (len > 65536 || (budget -= len) < 0)
                    throw new InvalidDataException("HKX array");
                if (array && kind == 2)
                    Num();
                object Scalar() =>
                    kind switch
                    {
                        0 => 0,
                        1 => (int)data[Take(1)],
                        2 or 8 => Num(),
                        3 => BitConverter.ToSingle(data, Take(4)),
                        >= 4 and <= 7 => Enumerable
                            .Range(0, 4 * (kind - 3))
                            .Select(_ => BitConverter.ToSingle(data, Take(4)))
                            .ToArray(),
                        10 => Str(),
                        _ => throw new InvalidDataException($"HKX type {kind}"),
                    };
                bool many = array || field.Size > 0;
                if (kind == 9)
                {
                    var children = Structs(
                        types.FindIndex(x => x.Name == field.Class),
                        many ? len : 1,
                        depth + 1,
                        inspect
                    );
                    obj.Set(field.Name, many ? children : children[0], inspect);
                }
                else if (!many)
                    obj.Set(field.Name, Scalar(), inspect);
                else if (kind is 2 or 8)
                    obj.Set(
                        field.Name,
                        Enumerable.Range(0, len).Select(_ => Num()).ToArray(),
                        inspect
                    );
                else
                    obj.Set(
                        field.Name,
                        kind switch
                        {
                            >= 4 and <= 7 => Enumerable
                                .Range(0, len)
                                .Select(_ => (float[])Scalar())
                                .ToArray(),
                            3 => Enumerable.Range(0, len).Select(_ => (float)Scalar()).ToArray(),
                            10 => Enumerable.Range(0, len).Select(_ => Str()).ToArray(),
                            _ => Enumerable.Range(0, len).Select(_ => (int)Scalar()).ToArray(),
                        },
                        inspect
                    );
            }
        }
        return rows;
    }

    public IEnumerable<AssetNode> Inspect()
    {
        var all = Read(inspect: true);
        return AssetNode.Pages(all.Count - 1, i => all[i + 1].Tree($"#{i + 1}   "));
    }
}
