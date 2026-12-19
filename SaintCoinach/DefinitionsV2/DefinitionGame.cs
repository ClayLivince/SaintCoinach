#nullable enable
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using SaintCoinach.Ex;
using SaintCoinach.IO;
using SaintCoinach.Schema.Formats.V2;
using SaintCoinach.Schema.GameData;
using SaintCoinach.Schema.Layout;
using SaintCoinach.Schema.Model;

namespace SaintCoinach.Definitions;

public sealed record GameClient(string Path, params Language[] Languages)
{
    /// <summary>Read only inferred, type-preserving fields when the exact EXH version is absent.</summary>
    public bool AllowInferredColumns { get; init; }
    public bool AllowPartialSheets { get; init; }
}

/// <summary>Independent language routes and release selections for each SqPack client.</summary>
public sealed partial class DefinitionGame : IDisposable
{
    private readonly Dictionary<Language, Source> routes = new();
    private readonly List<Source> sources = new();
    private readonly ConcurrentDictionary<(string, Language), Lazy<DefinedSheet>> sheets = new();
    private readonly ConcurrentDictionary<Language, Lazy<Xiv.ItemRelations>> itemRelations = new();
    internal Xiv.ItemRelations Relations(Language language)
    {
        EnsureOpen();
        return itemRelations.GetOrAdd(language, lang => new(() => new(Tables.In(lang)))).Value;
    }

    private volatile bool disposed;
    internal readonly Dictionary<string, SheetDefinition> Definitions;
    private readonly Func<string, SheetLayout?> snapshot;
    public XivRules Rules { get; }
    public string DefinitionSource { get; }
    public IReadOnlyCollection<string> ReleaseWarnings { get; } = Array.Empty<string>();
    public Language DefaultLanguage { get; }
    public IEnumerable<Language> Languages => routes.Keys;

    public DefinitionGame(Language defaultLanguage, params GameClient[] clients)
        : this(Environment.GetEnvironmentVariable("SAINTCOINACH_DEFINITIONS"), defaultLanguage, clients) { }

    public DefinitionGame(string? definitions, Language defaultLanguage, params GameClient[] clients)
        : this(definitions, ConfiguredRepository(definitions), defaultLanguage, clients) { }

    private static ReleaseOptions? ConfiguredRepository(string? directory) =>
        string.IsNullOrWhiteSpace(directory) &&
        Environment.GetEnvironmentVariable("SAINTCOINACH_DEFINITION_REPO") is { Length: > 0 } repo
            ? new ReleaseOptions(repo, Environment.GetEnvironmentVariable("SAINTCOINACH_DEFINITION_PIN"))
            : null;

    /// <summary>Use the supplied directory or the embedded definitions without consulting process configuration.</summary>
    public static DefinitionGame OpenLocal(string? definitions, Language defaultLanguage, params GameClient[] clients) =>
        new(definitions, null, defaultLanguage, clients);

    public static DefinitionGame Open(ReleaseOptions options, Language defaultLanguage, params GameClient[] clients) =>
        new(null, options, defaultLanguage, clients);

    private DefinitionGame(string? definitions, ReleaseOptions? options, Language defaultLanguage, GameClient[] clients)
    {
        var releases = options == null ? null : new DefinitionReleases(options);
        var selections = new Dictionary<string, Dictionary<string, ReleasedSheet>>();
        if (releases != null) ReleaseWarnings = releases.Warnings;
        if (string.IsNullOrWhiteSpace(definitions))
        {
            DefinitionSource = releases == null ? "embedded" : $"Git ({releases.Status})";
            (Definitions, snapshot) = DefinitionBundle.Load();
        }
        else
        {
            DefinitionSource = Path.GetFullPath(definitions);
            var warnings = new List<string>();
            Definitions = DefinitionJson.ReadDirectory(DefinitionSource, clients.All(c => c.AllowPartialSheets) ? warnings.Add : null);
            if (warnings.Count > 0) ReleaseWarnings = ReleaseWarnings.Concat(warnings).ToArray();
            snapshot = name => {
                var path = Path.Combine(DefinitionSource, "layouts", name);
                return System.IO.File.Exists(path) ? LayoutSnapshot.Read(path) : null;
            };
        }

        try
        {
            foreach (var client in clients)
            {
                var root = Path.GetFullPath(client.Path);
                var path = new[] { Path.Combine(root, "game", "sqpack"), Path.Combine(root, "sqpack"), root }
                    .FirstOrDefault(p => System.IO.Directory.Exists(Path.Combine(p, "ffxiv")))
                    ?? throw new DirectoryNotFoundException($"No sqpack under {root}.");
                var packs = new PackCollection(path);
                Source source;
                try { source = new Source(this, packs, path,client.AllowInferredColumns); }
                catch { packs.Dispose(); throw; }
                sources.Add(source);
                if (releases != null) source.SelectReleases(releases, selections);
                source.Excel.AllowPartialSheets = client.AllowPartialSheets;
                var available = client.AllowPartialSheets ? source.Excel.DetectLanguages().ToArray()
                    : source.Excel.GetInstalledLanguages("Item").ToArray();
                if (available.Length == 0) throw new InvalidDataException($"No complete Item language in {root}.");
                foreach (var language in client.Languages.Length == 0 ? available : client.Languages)
                {
                    if ((language == Language.None && !client.AllowPartialSheets) || !available.Contains(language))
                        throw new ArgumentException($"{root} does not provide {language}.");
                    if (!routes.TryAdd(language, source))
                        throw new ArgumentException($"Multiple clients for {language}. Specify the languages per client.");
                }
            }
            Rules = releases?.ResolveRules() ?? XivRules.Load(string.IsNullOrWhiteSpace(definitions)
                ? AppContext.BaseDirectory : DefinitionSource);
            if (Rules.Warning != null) ReleaseWarnings = ReleaseWarnings.Append(Rules.Warning).ToArray();
            if (routes.Count == 0) throw new ArgumentException("At least one client is required.", nameof(clients));
            DefaultLanguage = defaultLanguage == Language.None
                ? routes.ContainsKey(Language.English) ? Language.English : routes.Keys.First()
                : defaultLanguage;
            Route(DefaultLanguage);
        }
        catch { Dispose(); throw; }
    }

    internal void EnsureOpen() => ObjectDisposedException.ThrowIf(disposed, this);

    private Source Route(Language language)
    {
        EnsureOpen();
        return routes.TryGetValue(language, out var source) ? source :
            throw new NotSupportedException($"No client registered for {language}.");
    }

    public ExCollection GetExcel(Language language) => Route(language).Excel;
    public string ClientPath(Language language) => Route(language).Path;

    public string LayoutSignature(Language language) => Route(language).Signature;

    public bool CanReadSheet(string name,Language language)=>Route(language).CanRead(name);

    public DefinitionCheck CheckSheet(string name, Language language) => Route(language).Inspect(name);

    /// <summary>Checks top-level sheets, including removed and newly added ones. Does not read EXD rows.</summary>
    public IReadOnlyList<DefinitionCheck> CheckLayouts(Language language)
    {
        var source = Route(language);
        return source.Excel.AvailableSheets.Where(n => !n.Contains('/')).Union(source.Definitions.Keys)
            .Order(StringComparer.Ordinal).Select(source.Inspect).ToArray();
    }

    /// <summary>Display hints only. Never bind converters or generated properties using an inferred column.</summary>
    public IReadOnlyDictionary<int,string> PreviewNames(string name, Language language, Func<SheetLayout, SheetLayout, int[]> align) =>
        Route(language).PreviewNames(name, align);

    public DefinedSheet GetSheet(string name, Language? language = null)
    {
        var lang = language ?? DefaultLanguage;
        var source = Route(lang);
        return sheets.GetOrAdd((name, lang), static (key, s) =>
            new Lazy<DefinedSheet>(() => new DefinedSheet(s, key.Item1, key.Item2)), source).Value;
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        itemRelations.Clear();
        sheets.Clear();
        foreach (var source in sources) source.Excel.PackCollection.Dispose();
    }

    internal sealed class Source(DefinitionGame game, PackCollection packs, string path,bool allowInference)
    {
        internal readonly DefinitionGame Game = game;
        internal readonly string Path = path;
        internal readonly ExCollection Excel = new(packs);
        private readonly ConcurrentDictionary<string, Lazy<DefinitionCheck>> checks = new();
        private readonly ConcurrentDictionary<string, Lazy<Binding>> bindings = new();

        internal Dictionary<string, SheetDefinition> Definitions { get; private set; } = game.Definitions;
        private string[]? genericTargets;
        internal string[] GenericTargets => System.Threading.LazyInitializer.EnsureInitialized(ref genericTargets,
            () => Definitions.Values.Where(d => d.Versions.Any(v => v.IsGenericReferenceTarget))
                .Select(d => d.Sheet).Order(StringComparer.Ordinal).ToArray());

        private Dictionary<string, ReleasedSheet> selected = new();
        private Dictionary<string, SheetLayout>? headers;
        private string? signature;
        private bool pinned;
        internal string Signature => signature ??= ClientSignature.Compute(Headers.Values);
        private Dictionary<string, SheetLayout> Headers => headers ??= Excel.AvailableSheets
            .Where(n => !n.Contains('/')).ToDictionary(n => n, ReadLayout, StringComparer.Ordinal);

        internal void SelectReleases(DefinitionReleases releases, Dictionary<string, Dictionary<string, ReleasedSheet>> selections)
        {
            if (!selections.TryGetValue(Signature, out var matches))
                selections[Signature] = matches = releases.Resolve(Headers);
            selected = matches;
            pinned = releases.Pinned;
            Definitions = pinned ? new(StringComparer.Ordinal) : new(Game.Definitions, StringComparer.Ordinal);
            foreach (var pair in selected) Definitions[pair.Key] = pair.Value.Definition;
        }

        internal DefinitionCheck Inspect(string name) =>
            checks.GetOrAdd(name, static (n, s) => new Lazy<DefinitionCheck>(() => s.Check(n)), this).Value;

        internal IReadOnlyDictionary<int,string> PreviewNames(string name, Func<SheetLayout, SheetLayout, int[]> align)
        {
            var best=Infer(name,align);
            return best?.Fields.Values.ToDictionary(f=>f.Column,f=>f.Name!) ?? new Dictionary<int,string>();
        }

        private Binding? Infer(string name,Func<SheetLayout,SheetLayout,int[]> align)
        {
            Binding? best=null;
            if (!Definitions.TryGetValue(name, out var definition)) return null;
            var target = ReadLayout(name);
            if (definition.FindVersion(target.Fingerprint) != null) return null;
            foreach (var version in definition.Versions.AsEnumerable().Reverse())
            foreach (var id in version.Fingerprints)
            {
                var old = Game.snapshot($"{LayoutSnapshot.SheetFileStem(name)}.{id}.json");
                if (old == null || old.Fingerprint != id || old.Name != name || old.IsSubrow != target.IsSubrow) continue;
                var mapping = align(old, target).ToArray();
                var used=new HashSet<int>();
                for(int i=0;i<mapping.Length;i++)
                {
                    int to=mapping[i];
                    if(i>=old.Columns.Count || (uint)to>=target.Columns.Count ||
                        old.Columns[i].Type!=target.Columns[to].Type || !used.Add(to))mapping[i]=-1;
                }
                var candidate=new Binding(name,version,mapping);
                if(candidate.Fields.Count>(best?.Fields.Count??0))best=candidate;
            }
            return best;
        }

        internal bool CanRead(string name)
        {
            var check=Inspect(name);
            if(check.Compatible)return true;
            if(!allowInference || check.Status!=LayoutStatus.MissingVersion || pinned)return false;
            try { return Bind(name).Fields.Count>0; }
            catch(InvalidDataException){return false;}
        }

        private SheetLayout ReadLayout(string name)
        {
            var h = Excel.GetHeader(name);
            return new SheetLayout(name, h.Variant == 2,
                h.Columns.Select(c => new ExcelColumn(c.Index, (ColumnType)c.Type, checked((ushort)c.Offset))).ToArray())
                { FixedRowSize = checked((ushort)h.FixedSizeDataLength) };
        }

        private DefinitionCheck Check(string name)
        {
            if (!Excel.SheetExists(name)) return DefinitionCheck.Absent(name);
            var layout = headers?.GetValueOrDefault(name) ?? ReadLayout(name);
            if (selected.TryGetValue(name, out var release))
                return new DefinitionCheck(name, LayoutStatus.Compatible, layout.Fingerprint, null, [])
                    { ReleaseCommit = release.Commit, ReleaseBranch = release.Branch };
            if (pinned)
                return new DefinitionCheck(name, LayoutStatus.MissingVersion, layout.Fingerprint,
                    new LayoutComparison("No matching sheet and EXH snapshot in pinned release", []), []);
            var definition = Definitions.GetValueOrDefault(name);
            return DefinitionCheck.Evaluate(layout, definition, LayoutComparison.Check(layout, definition, Game.snapshot));
        }

        private Binding? Fallback(string name,DefinitionCheck check) =>
            allowInference && !pinned && check.Status==LayoutStatus.MissingVersion
            ? Infer(name,(a,b)=>Schema.Migration.ColumnAligner.Align(a,b).NewOf) : null;

        internal Binding Bind(string name) => bindings.GetOrAdd(name, static (n, source) =>
            new Lazy<Binding>(() =>
            {
                var check = source.Inspect(n);
                if(source.Fallback(n,check) is {} partial)return partial;
                if (!check.Compatible)
                    throw new InvalidDataException($"{source.Path}/{n}: {check.Status}. {check.Difference?.Summary ?? check.Issues.FirstOrDefault()?.Message}");
                var version = source.Definitions[n].FindVersion(check.Fingerprint!.Value)!;
                return new Binding(n, version);
            }), this).Value;
    }
}
