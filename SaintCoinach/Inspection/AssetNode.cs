#nullable enable
using System;
using System.Collections.Generic;
using System.IO;

namespace SaintCoinach.Inspection;

public sealed record AssetNode(
    string Title,
    Func<IEnumerable<AssetNode>>? Children = null,
    string? Link = null
)
{
    public static IEnumerable<AssetNode> Pages(int count, Func<int, AssetNode> item, int start = 0)
    {
        if (count < 0 || count > 3000000)
            throw new InvalidDataException("Invalid item count");
        int width =
            count <= 256 ? 1
            : count <= 65536 ? 256
            : 65536;
        for (int i = start; i < start + count; i += width)
        {
            int first = i,
                n = Math.Min(width, start + count - i);
            yield return width == 1
                ? item(i)
                : new($"[{i:N0} – {i + n - 1:N0}]", () => Pages(n, item, first));
        }
    }
}
