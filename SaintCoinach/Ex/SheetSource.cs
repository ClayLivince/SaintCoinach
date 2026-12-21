#nullable enable
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using SaintCoinach.Definitions;
using SaintCoinach.IO;
using SaintCoinach.Schema.GameData;
using SaintCoinach.Schema.Layout;
using SaintCoinach.Schema.Model;

namespace SaintCoinach.Ex;

internal sealed class SheetSource(
    ARealmReversed game,
    PackCollection packs,
    string path,
    GameClient client
)
{
    #region Fields

    internal readonly ARealmReversed Game = game;
    internal readonly string Path = path;
    internal readonly ExcelReader Reader = new(packs, client.AllowPartialSheets);
    private readonly ConcurrentDictionary<string, Lazy<DefinitionCheck>> checks = new();
    private readonly ConcurrentDictionary<string, Lazy<Binding>> bindings = new();

    #endregion

    internal Dictionary<string, SheetDefinition> Definitions { get; private set; } =
        game.Definitions;
    private Func<string, SheetLayout?> snapshot = game.Snapshot;
    internal string DefinitionSource { get; private set; } = game.DefinitionSource;
    private XivRules? localRules;
    internal XivRules Rules => localRules ?? Game.Rules;

    internal void UseLocalDefinitions(string directory, List<string> warnings)
    {
        DefinitionSource = System.IO.Path.GetFullPath(directory);
        (Definitions, snapshot) = DefinitionBundle.ReadDirectory(
            DefinitionSource,
            client.AllowPartialSheets ? warnings.Add : null
        );
        if (System.IO.File.Exists(System.IO.Path.Combine(DefinitionSource, XivRules.RelativePath)))
        {
            localRules = XivRules.Load(DefinitionSource);
            if (localRules.Warning != null)
                warnings.Add(localRules.Warning);
        }
    }

    private string[]? genericTargets;
    internal string[] GenericTargets =>
        LazyInitializer.EnsureInitialized(
            ref genericTargets,
            () =>
                Definitions
                    .Values.Where(d => d.Versions.Any(v => v.IsGenericReferenceTarget))
                    .Select(d => d.Sheet)
                    .Order(StringComparer.Ordinal)
                    .ToArray()
        );

    private Dictionary<string, ReleasedSheet> selected = new();
    private Dictionary<string, SheetLayout>? headers;
    private string? signature;
    private bool pinned;

    #region Properties

    internal string Signature =>
        LazyInitializer.EnsureInitialized(
            ref signature,
            () => ClientSignature.Compute(Headers.Values)
        );
    private Dictionary<string, SheetLayout> Headers =>
        LazyInitializer.EnsureInitialized(
            ref headers,
            () =>
                Reader
                    .AvailableSheets.Where(n => !n.Contains('/'))
                    .ToDictionary(n => n, ReadLayout, StringComparer.Ordinal)
        );

    #endregion

    internal void SelectReleases(
        DefinitionReleases releases,
        Dictionary<string, Dictionary<string, ReleasedSheet>> selections
    )
    {
        if (!selections.TryGetValue(Signature, out var matches))
            selections[Signature] = matches = releases.Resolve(Headers);
        selected = matches;
        pinned = releases.Pinned;
        Definitions = pinned
            ? new(StringComparer.Ordinal)
            : new(Game.Definitions, StringComparer.Ordinal);
        foreach (var pair in selected)
            Definitions[pair.Key] = pair.Value.Definition;
    }

    internal DefinitionCheck Inspect(string name) =>
        checks
            .GetOrAdd(name, static (n, s) => new Lazy<DefinitionCheck>(() => s.Check(n)), this)
            .Value;

    internal IReadOnlyDictionary<int, string> PreviewNames(
        string name,
        Func<SheetLayout, SheetLayout, int[]> align
    )
    {
        var best = Infer(name, align);
        return best?.Fields.Values.ToDictionary(f => f.Column, f => f.Name!)
            ?? new Dictionary<int, string>();
    }

    private Binding? Infer(string name, Func<SheetLayout, SheetLayout, int[]> align)
    {
        Binding? best = null;
        if (!Definitions.TryGetValue(name, out var definition))
            return null;
        var target = ReadLayout(name);
        if (definition.FindVersion(target.Fingerprint) != null)
            return null;
        foreach (var version in definition.Versions.AsEnumerable().Reverse())
        foreach (var id in version.Fingerprints)
        {
            var old = snapshot($"{LayoutSnapshot.SheetFileStem(name)}.{id}.json");
            if (
                old == null
                || old.Fingerprint != id
                || old.Name != name
                || old.IsSubrow != target.IsSubrow
            )
                continue;
            var mapping = align(old, target).ToArray();
            var used = new HashSet<int>();
            for (int i = 0; i < mapping.Length; i++)
            {
                int to = mapping[i];
                if (
                    i >= old.Columns.Count
                    || (uint)to >= target.Columns.Count
                    || old.Columns[i].Type != target.Columns[to].Type
                    || !used.Add(to)
                )
                    mapping[i] = -1;
            }
            var candidate = new Binding(name, version, mapping);
            if (candidate.Fields.Count > (best?.Fields.Count ?? 0))
                best = candidate;
        }
        return best;
    }

    internal bool CanRead(string name)
    {
        var check = Inspect(name);
        if (check.Compatible)
            return true;
        if (!client.AllowInferredColumns || check.Status != LayoutStatus.MissingVersion || pinned)
            return false;
        try
        {
            return Bind(name).Fields.Count > 0;
        }
        catch (InvalidDataException)
        {
            return false;
        }
    }

    private SheetLayout ReadLayout(string name)
    {
        var h = Reader.GetHeader(name);
        return new SheetLayout(
            name,
            h.Variant == 2,
            h.Columns.Select(c => new ExcelColumn(
                    c.Index,
                    (ColumnType)c.Type,
                    checked((ushort)c.Offset)
                ))
                .ToArray()
        )
        {
            FixedRowSize = checked((ushort)h.FixedSizeDataLength),
        };
    }

    private DefinitionCheck Check(string name)
    {
        if (!Reader.SheetExists(name))
            return DefinitionCheck.Absent(name);
        var layout = headers?.GetValueOrDefault(name) ?? ReadLayout(name);
        if (selected.TryGetValue(name, out var release))
            return new DefinitionCheck(name, LayoutStatus.Compatible, layout.Fingerprint, null, [])
            {
                ReleaseCommit = release.Commit,
                ReleaseBranch = release.Branch,
            };
        if (pinned)
            return new DefinitionCheck(
                name,
                LayoutStatus.MissingVersion,
                layout.Fingerprint,
                new LayoutComparison("No matching sheet and EXH snapshot in pinned release", []),
                []
            );
        var definition = Definitions.GetValueOrDefault(name);
        return DefinitionCheck.Evaluate(
            layout,
            definition,
            LayoutComparison.Check(layout, definition, snapshot)
        );
    }

    private Binding? Fallback(string name, DefinitionCheck check) =>
        client.AllowInferredColumns && !pinned && check.Status == LayoutStatus.MissingVersion
            ? Infer(name, (a, b) => Schema.Migration.ColumnAligner.Align(a, b).NewOf)
            : null;

    internal Binding Bind(string name) =>
        bindings
            .GetOrAdd(
                name,
                static (n, source) =>
                    new Lazy<Binding>(() =>
                    {
                        var check = source.Inspect(n);
                        if (source.Fallback(n, check) is { } partial)
                            return partial;
                        if (!check.Compatible)
                            throw new InvalidDataException(
                                $"{source.Path}/{n}: {check.Status}. {check.Difference?.Summary ?? check.Issues.FirstOrDefault()?.Message}"
                            );
                        var version = source.Definitions[n].FindVersion(check.Fingerprint!.Value)!;
                        return new Binding(n, version);
                    }),
                this
            )
            .Value;
}
