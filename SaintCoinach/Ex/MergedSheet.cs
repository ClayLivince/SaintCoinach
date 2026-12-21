#nullable enable
using System;
using System.Collections;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Linq;
using SaintCoinach.Definitions;

namespace SaintCoinach.Ex;

/// <summary>Populated views in preference order. No row or decoded text is retained here.</summary>
internal sealed class MergedSources(DefinedSheet[] sheets)
{
    internal static readonly MergedSources Empty = new([]);
    internal DefinedSheet[] Sheets => sheets;
    internal IEnumerable<DefinedSheet> Localizations => sheets.DistinctBy(s => s.Language);
    internal IEnumerable<DefinedSheet> Variants => sheets.DistinctBy(s => s.GameData.Client);

    internal DefinedSheet? Find(Language language)
    {
        foreach (var sheet in sheets)
            if (sheet.Language == language)
                return sheet;
        return null;
    }
}

/// <summary>Union by physical keys, with whole rows selected independently of column positions.</summary>
public abstract class MergedTable<T> : IEnumerable<T>
    where T : TypedRecord, ISheetType<T>
{
    private readonly ARealmReversed game;
    private readonly MergedSources candidates;
    private readonly ConcurrentDictionary<(int Id, int? Sub), MergedSources> available = new();
    private readonly Lazy<int[]> keys;

    /// <summary>Includes clients with no matching definition so they can be distinguished from empty rows.</summary>
    public IReadOnlyDictionary<ClientInstallation, DefinitionCheck> Checks { get; }
    public IReadOnlyDictionary<ClientInstallation, string> SkippedClients { get; }
    public IReadOnlyList<ClientInstallation> InferredClients { get; }

    internal MergedTable(ARealmReversed game, bool subrows)
    {
        this.game = game;
        var checks = new Dictionary<ClientInstallation, DefinitionCheck>();
        var skipped = new Dictionary<ClientInstallation, string>();
        var sheets = new List<DefinedSheet>();
        var inferred = new List<ClientInstallation>();
        foreach (var client in game.Clients.OrderByDescending(c => c == game.DefaultClient))
        {
            if (client.Edition == ClientEdition.Benchmark)
            {
                skipped[client] = "Benchmark";
                continue;
            }

            var data = client.GameData;
            if (data.Reader.AllowPartialSheets && !data.Packs.FileExists($"exd/{T.SheetName}.exh"))
            {
                checks[client] = DefinitionCheck.Absent(T.SheetName);
                skipped[client] = "Missing header";
                continue;
            }
            var check = data.CheckSheet<T>();
            checks.Add(client, check);
            if (!data.CanReadSheet<T>())
            {
                skipped[client] = check.Status.ToString();
                continue;
            }
            var header = data.Reader.GetHeader(T.SheetName);
            if ((header.Variant == 2) != subrows)
            {
                skipped[client] = "Incompatible row variant";
                continue;
            }
            int before = sheets.Count;
            foreach (
                var language in client.Languages.OrderByDescending(l => l == client.DefaultLanguage)
            )
            {
                var physical = header.AvailableLanguagesCount == 0 ? Language.None : language;
                if (physical != Language.None && !header.AvailableLanguages.Contains(physical))
                    continue;
                if (
                    data.Reader.AllowPartialSheets
                        ? !header.DataFileRanges.Any(page =>
                            data.Packs.FileExists(header.PagePath(page, physical))
                        )
                        : header.MissingPages(data.Packs, physical) != 0
                )
                    continue;
                var sheet = client.In(language).GetDefinedSheet<T>();
                if (sheet.DataLanguage == physical)
                    sheets.Add(sheet);
            }
            if (before == sheets.Count)
                skipped[client] = "No installed pages";
            else if (sheets[before].IsInferred)
                inferred.Add(client);
        }
        Checks = checks.AsReadOnly();
        InferredClients = inferred.AsReadOnly();
        SkippedClients = skipped.AsReadOnly();
        if (sheets.Count == 0)
            throw new InvalidDataException(
                $"No readable installation for {T.SheetName}. "
                    + string.Join(", ", skipped.Select(p => $"{p.Key.Path} ({p.Value})"))
            );
        candidates = new MergedSources(sheets.ToArray());
        keys = new Lazy<int[]>(() =>
            sheets.SelectMany(sheet => sheet.Keys).Distinct().Order().Where(HasRows).ToArray()
        );
    }

    public IEnumerable<int> Keys
    {
        get
        {
            game.EnsureOpen();
            return keys.Value;
        }
    }

    private protected abstract bool HasRows(int id);

    private protected IEnumerable<int> SubIds(int id)
    {
        game.EnsureOpen();
        return candidates
            .Sheets.SelectMany(sheet =>
                sheet.TryGetRow(id, out var parent)
                    ? ((Variant2.DataRow)parent!.Row).SubRowKeys
                    : []
            )
            .Distinct()
            .Order();
    }

    private protected MergedSources Sources(int id, int? sub)
    {
        game.EnsureOpen();
        var key = (id, sub);
        if (available.TryGetValue(key, out var cached))
            return cached;
        var selection = SelectSources(id, sub);
        // Avoid growing the cache for arbitrary key misses.
        return selection == MergedSources.Empty ? selection : available.GetOrAdd(key, selection);
    }

    private MergedSources SelectSources(int id, int? sub)
    {
        // Most rows are populated everywhere. Reuse the full view list in that case.
        var all = candidates.Sheets;
        List<DefinedSheet>? subset = null;
        for (int i = 0; i < all.Length; i++)
        {
            var sheet = all[i];
            if (sheet.TryGetRow(id, out var row, sub) && !T.IsEmpty(row!))
                subset?.Add(sheet);
            else
                subset ??= [.. all.AsSpan(0, i)];
        }
        return subset switch
        {
            null => candidates,
            { Count: 0 } => MergedSources.Empty,
            _ => new MergedSources(subset.ToArray()),
        };
    }

    private protected bool TryRead(int id, int? sub, [NotNullWhen(true)] out T? row)
    {
        var sources = Sources(id, sub);
        row = null;
        if (sources.Sheets.Length == 0)
            return false;
        var sheet = sources.Sheets[0];
        var primary = sheet.Get(id, sub);
        row = T.Create(new DefinedValue(sheet, primary.Row, id, sub, "", sources));
        return true;
    }

    public abstract IEnumerator<T> GetEnumerator();

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
}

public sealed class MergedSheet<T> : MergedTable<T>
    where T : TypedRecord, ISheetRow<T>
{
    internal MergedSheet(ARealmReversed game)
        : base(game, false) { }

    private protected override bool HasRows(int id) => Sources(id, null).Sheets.Length != 0;

    public T this[int id] =>
        TryGetRow(id, out var row)
            ? row
            : throw new KeyNotFoundException($"No populated {T.SheetName}#{id}.");

    public bool TryGetRow(int id, [NotNullWhen(true)] out T? row) => TryRead(id, null, out row);

    public T? GetOrDefault(int id) => TryGetRow(id, out var row) ? row : null;

    public override IEnumerator<T> GetEnumerator() => Keys.Select(id => this[id]).GetEnumerator();
}

public sealed class MergedSubrowSheet<T> : MergedTable<T>
    where T : TypedRecord, ISubrow<T>
{
    internal MergedSubrowSheet(ARealmReversed game)
        : base(game, true) { }

    private protected override bool HasRows(int id) =>
        SubIds(id).Any(sub => Sources(id, sub).Sheets.Length != 0);

    public T this[int id, int subId] =>
        TryGetRow(id, subId, out var row)
            ? row
            : throw new KeyNotFoundException($"No populated {T.SheetName}#{id}.{subId}.");
    public IEnumerable<T> this[int id] => GetOrEmpty(id);

    public bool TryGetRow(int id, int subId, [NotNullWhen(true)] out T? row) =>
        TryRead(id, subId, out row);

    public IEnumerable<T> GetOrEmpty(int id)
    {
        foreach (var sub in SubIds(id))
            if (TryGetRow(id, sub, out var row))
                yield return row;
    }

    public override IEnumerator<T> GetEnumerator() => Keys.SelectMany(GetOrEmpty).GetEnumerator();
}
