using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace SaintCoinach.Inspection;

public sealed record WordList(bool Blocked, string[] Words);

public sealed record DicFile(char[] Skipped, (char From, char To)[] Replacements, WordList[] Lists)
{
    public static DicFile Read(ReadOnlyMemory<byte> data)
    {
        var reader = new AssetBuffer(data);
        int count = reader.ReadInt32(0x810c);
        if ((uint)count > 256)
            throw new InvalidDataException("Invalid dictionary map count");
        int end = 0x8124 + 512 * count;
        reader.Check(0, end);
        var skipped = new List<char>();
        var replacements = new List<(char, char)>();
        for (int i = 0; i < 65536; i++)
        {
            if (char.IsSurrogate((char)i))
                continue;
            if ((reader.ReadByte(12 + i / 8) & (1 << (i % 8))) != 0)
                skipped.Add((char)i);
            int map = reader.ReadByte(0x800c + (i >> 8));
            if (map == 0 || map > count)
                continue;
            char to = (char)reader.ReadUInt16(0x8124 + (map - 1) * 512 + (i & 255) * 2);
            if (to != i && !char.IsSurrogate(to))
                replacements.Add(((char)i, to));
        }
        return new(
            skipped.ToArray(),
            replacements.ToArray(),
            reader
                .Rows(0x8110, 5, 4, reader.ReadInt32)
                .Where(offset => offset != 0)
                .Select(offset => List(reader, offset, end))
                .ToArray()
        );
    }

    private static WordList List(AssetBuffer file, int p, int minimum)
    {
        if (p < minimum)
            throw new InvalidDataException("Invalid dictionary list offset");
        var header = file.Slice(p, 556);
        var tables = header.Rows(
            0,
            5,
            4,
            i => file.Slice(p + 556 + header.ReadInt32(i), header.ReadInt32(i + 20))
        );
        var begin = tables[0];
        var inner = tables[1];
        var chars = tables[2];
        var text = tables[3];
        var nodes = tables[4];
        var visited = new HashSet<int>();
        var words = new List<string>();
        var stack = new Stack<(int Node, string Prefix)>();
        long budget = 32L * file.Length;
        for (int block = 0; block < 256; block++)
        {
            int map = header.ReadUInt16(44 + block * 2);
            if (map == 0)
                continue;
            for (int i = 0; i < 256; i++)
            {
                int at = (map * 256 + i) * 2;
                if (at > begin.Length - 2)
                    break;
                int root = begin.ReadUInt16(at);
                if (root == 0)
                    continue;
                stack.Push((root, ((char)(block * 256 + i)).ToString()));
                while (stack.TryPop(out var step))
                {
                    if (step.Node == 0)
                    {
                        words.Add(step.Prefix);
                        continue;
                    }
                    if (!visited.Add(step.Node))
                        continue;
                    int recordOffset = step.Node * 16;
                    bool multi = nodes.ReadInt32(recordOffset) != 0;
                    int siblings = nodes.ReadInt32(recordOffset + 4),
                        child = nodes.ReadInt32(recordOffset + 8),
                        start = nodes.ReadInt32(recordOffset + 12);
                    if (siblings < 0 || child < 0 || start < 0)
                        throw new InvalidDataException("Invalid trie node");
                    if (multi)
                        siblings = Math.Min(1, siblings);
                    else
                        chars.Check(start, checked(siblings * 2));
                    for (int j = siblings - 1; j >= 0; j--)
                    {
                        string suffix;
                        if (multi)
                        {
                            int stop = start;
                            text.Check(start, 0);
                            while (stop <= text.Length - 2 && text.ReadUInt16(stop) != 0)
                                stop += 2;
                            suffix = Encoding.Unicode.GetString(text.Data.Span[start..stop]);
                        }
                        else
                        {
                            char c = (char)chars.ReadUInt16(start + 2 * j);
                            suffix = c == 0 ? "" : c.ToString();
                        }
                        if ((budget -= 1 + step.Prefix.Length + suffix.Length) < 0)
                            throw new InvalidDataException("Excessive dictionary expansion");
                        int next =
                            child != 0 && child < inner.Length / 2 - j
                                ? inner.ReadUInt16(2 * (child + j))
                                : 0;
                        stack.Push((next, step.Prefix + suffix));
                    }
                }
            }
        }
        return new(header.ReadInt32(40) == 1, words.ToArray());
    }
}
