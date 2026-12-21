using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using SaintCoinach.Ex;
using SC = SaintCoinach.IO;

namespace SaintCoinach.Imaging;

public static class IconHelper
{
    #region Fields

    public static bool PreferHighRes = false;

    #endregion

    public static string PathFor(int id, string folder = "", bool high = false)
    {
        folder = (folder ?? "").Trim('/');
        return $"ui/icon/{id / 1000:D3}000/{(folder.Length == 0 ? "" : folder + "/")}{id:D6}{(high ? "_hr1" : "")}.tex";
    }

    public static ImageFile GetIcon(SC.PackCollection pack, int nr) => GetIcon(pack, "", nr);

    public static ImageFile GetIcon(SC.PackCollection pack, Language language, int nr) =>
        GetIcon(pack, language.GetCode(), nr);

    public static ImageFile GetIcon(SC.PackCollection pack, string type, int nr)
    {
        foreach (var folder in string.IsNullOrEmpty(type) ? new[] { "" } : new[] { type, "" })
        foreach (var large in new[] { PreferHighRes, !PreferHighRes })
            if (
                pack.TryGetFile(PathFor(nr, folder, large), out var file) && file is ImageFile image
            )
                return image;
        return null;
    }

    public static IEnumerable<string> Paths(int id, Language lang, bool high, bool hq)
    {
        var langFolder = lang.GetCode();
        var folders = hq ? new[] { "hq", langFolder, "" } : new[] { langFolder, "", "hq" };
        // Preserve the requested translation even if only the other resolution exists.
        foreach (var sub in folders.Distinct())
        foreach (var large in new[] { high, !high })
            yield return PathFor(id, sub, large);
    }

    public static Pixels LoadIcon(
        SC.PackCollection packs,
        Language language,
        int id,
        bool high,
        bool hq,
        int bound,
        CancellationToken ct
    ) => LoadIcon(packs, language, id, high, hq, bound, ct, false);

    public static Pixels LoadIcon(
        SC.PackCollection packs,
        Language language,
        int id,
        bool high,
        bool hq,
        int bound,
        CancellationToken ct,
        bool exactResolution
    ) => LoadIcon(packs, language, id, high, hq, bound, ct, out _, exactResolution);

    public static Pixels LoadIcon(
        SC.PackCollection packs,
        Language language,
        int id,
        bool high,
        bool hq,
        int bound,
        CancellationToken ct,
        out bool loadedHigh,
        bool exactResolution = false
    )
    {
        foreach (string path in Paths(id, language, high, hq))
        {
            ct.ThrowIfCancellationRequested();
            loadedHigh = path.EndsWith("_hr1.tex", StringComparison.Ordinal);
            if (exactResolution && loadedHigh != high)
                continue;
            if (packs.TryGetFile(path, out var f) && f is ImageFile tex)
            {
                var result = TextureDecoder.Decode(tex, bound, ct);
                return result with { Info = path + "    " + result.Info };
            }
        }
        throw new FileNotFoundException("No texture for icon " + id);
    }

    public static Dictionary<Language, HashSet<int>> ScanLanguages(
        SC.PackCollection packs,
        CancellationToken ct
    )
    {
        var result = new Dictionary<Language, HashSet<int>>();
        var folders = LanguageExtensions.Languages.ToDictionary(l => l.GetCode());
        folders[""] = folders["hq"] = Language.None;
        foreach (
            var pack in packs.InstalledVariants(SC.PackIdentifier.Get("ui/icon/000000/000001.tex"))
        )
        foreach (var (id, folder, _) in Entries(pack, folders.Keys, ct))
        {
            var language = folders[folder];
            if (!result.TryGetValue(language, out var ids))
                result[language] = ids = new();
            ids.Add(id);
        }
        return result;
    }

    public static int[] Scan(SC.PackCollection packs, Language language, CancellationToken ct) =>
        packs
            .InstalledVariants(SC.PackIdentifier.Get("ui/icon/000000/000001.tex"))
            .SelectMany(pack => ScanPaths(pack, new[] { "", language.GetCode(), "hq" }, ct))
            .Select(x => x.Id)
            .Distinct()
            .Order()
            .ToArray();

    public static IEnumerable<(int Id, string Path)> ScanPaths(
        SC.Pack pack,
        IEnumerable<string> folders,
        CancellationToken ct
    ) => Entries(pack, folders, ct).Select(e => (e.Id, PathFor(e.Id, e.Folder, e.High)));

    static IEnumerable<(int Id, string Folder, bool High)> Entries(
        SC.Pack pack,
        IEnumerable<string> folders,
        CancellationToken ct
    )
    {
        var variants = folders.Distinct().ToArray();
        byte[] normal = "000000.tex"u8.ToArray(),
            high = "000000_hr1.tex"u8.ToArray();
        for (int group = 0; group < 1000; group++)
        {
            ct.ThrowIfCancellationRequested();
            string root = $"ui/icon/{group:D3}000";
            var prefixes = variants
                .Select(v => (Folder: v, Path: v.Length == 0 ? root : root + "/" + v))
                .ToArray();
            if (pack.Source is SC.Index2Source full)
            {
                // Reuse each directory CRC and the fixed-width filename buffers.
                var seeds = prefixes
                    .Select(p => (p.Folder, Seed: SC.Hash.Compute(p.Path + "/")))
                    .ToArray();
                for (int id = group * 1000; id < (group + 1) * 1000; id++)
                {
                    id.TryFormat(normal.AsSpan(0, 6), out _, "D6");
                    normal.AsSpan(0, 6).CopyTo(high);
                    foreach (var (folder, seed) in seeds)
                    {
                        if (
                            full.Index.Files.TryGetValue(
                                SC.Hash.Compute(seed, normal, 0, normal.Length),
                                out var a
                            ) && !a.IsCollision
                        )
                            yield return (id, folder, false);
                        if (
                            full.Index.Files.TryGetValue(
                                SC.Hash.Compute(seed, high, 0, high.Length),
                                out var b
                            ) && !b.IsCollision
                        )
                            yield return (id, folder, true);
                    }
                }
            }
            else if (pack.Source is SC.IndexSource index)
            {
                var dirs = prefixes
                    .Select(p =>
                        (
                            p.Folder,
                            Dir: index.Index.Directories.GetValueOrDefault(SC.Hash.Compute(p.Path))
                        )
                    )
                    .Where(x => x.Dir != null)
                    .ToArray();
                if (dirs.Length == 0)
                    continue;
                for (int id = group * 1000; id < (group + 1) * 1000; id++)
                {
                    uint low = SC.Hash.Compute($"{id:D6}.tex"),
                        hr = SC.Hash.Compute($"{id:D6}_hr1.tex");
                    foreach (var (folder, dir) in dirs)
                    {
                        if (dir.Files.TryGetValue(low, out var a) && !a.IsCollision)
                            yield return (id, folder, false);
                        if (dir.Files.TryGetValue(hr, out var b) && !b.IsCollision)
                            yield return (id, folder, true);
                    }
                }
            }
        }
    }
}
