#nullable enable
using System.Collections.Generic;
using System.IO;
using System.Threading;
using SaintCoinach.Ex;
using SC = SaintCoinach.IO;

namespace SaintCoinach.Inspection;

/// <summary>Physical identities only. No definitions, inferred names or language-specific captions.</summary>
public static class ClientInventory
{
    public static IEnumerable<(int Row, int? Sub)> Keys(
        IDataSheet<IDataRow> sheet,
        CancellationToken token
    )
    {
        foreach (var id in sheet.Keys)
        {
            token.ThrowIfCancellationRequested();
            if (sheet.Header.Variant == 2 && sheet[id] is Ex.Variant2.DataRow parent)
            {
                foreach (var sub in parent.SubRowKeys)
                    yield return (id, sub);
            }
            else
                yield return (id, null);
        }
    }

    public static string Build(SC.PackCollection packs)
    {
        var dir = packs.DataDirectory.Parent;
        if (dir == null)
            return "";
        var path = Path.Combine(dir.FullName, "ffxivgame.ver");
        return File.Exists(path) ? System.IO.File.ReadAllText(path).Trim() : "";
    }

    // When both indexes exist, join them within this pack only. DAT offsets are never cross-build keys.
    public static Dictionary<(byte Dat, long Offset), uint> FullHashes(
        SC.Pack pack,
        CancellationToken token
    )
    {
        var result = new Dictionary<(byte, long), uint>();
        if (pack.Source is SC.Index2Source)
            return result;
        var index = pack.ReadFullIndex();
        if (index == null)
            return result;
        var duplicates = new HashSet<(byte, long)>();
        foreach (var f in index.Files.Values)
        {
            token.ThrowIfCancellationRequested();
            if (f.IsCollision)
                continue;
            var address = (f.DatFile, f.Offset);
            if (!result.TryAdd(address, f.FileKey))
                duplicates.Add(address);
        }
        foreach (var key in duplicates)
            result.Remove(key);
        return result;
    }
}
