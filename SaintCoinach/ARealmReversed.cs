#nullable enable
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using SaintCoinach.Definitions;
using SaintCoinach.Ex;
using SaintCoinach.IO;
using SaintCoinach.Schema.Layout;
using SaintCoinach.Schema.Model;

namespace SaintCoinach;

/// <summary>Independent language routes and release selections for each SqPack client.</summary>
public sealed class ARealmReversed : IDisposable
{
    // A null entry indicates that explicit installation selection is required.
    private readonly Dictionary<Language, ExCollection?> routes = new();
    private readonly List<SheetSource> sources = new();
    private readonly ConcurrentDictionary<Type, Lazy<object>> mergedSheets = new();
    private volatile bool disposed;
    internal readonly Dictionary<string, SheetDefinition> Definitions;
    internal readonly Func<string, SheetLayout?> Snapshot;

    public IReadOnlyList<ClientInstallation> Clients { get; }
    public ClientInstallation DefaultClient { get; }
    public ExCollection GameData => DefaultClient.GameData;
    public PackCollection Packs => GameData.Packs;
    public Xiv.SheetCatalog Tables => GameData.Tables;
    public XivRules Rules { get; }
    public string DefinitionSource { get; }
    public IReadOnlyCollection<string> ReleaseWarnings { get; } = Array.Empty<string>();
    public Language DefaultLanguage => DefaultClient.DefaultLanguage;
    public IEnumerable<Language> Languages => routes.Keys;

    public ARealmReversed(string gamePath, Language language)
        : this(language, new GameClient(gamePath)) { }

    public ARealmReversed(Language defaultLanguage, params GameClient[] clients)
        : this(
            Environment.GetEnvironmentVariable("SAINTCOINACH_DEFINITIONS"),
            defaultLanguage,
            clients
        ) { }

    public ARealmReversed(
        string? definitions,
        Language defaultLanguage,
        params GameClient[] clients
    )
        : this(definitions, ConfiguredRepository(definitions), defaultLanguage, clients) { }

    private static ReleaseOptions? ConfiguredRepository(string? directory) =>
        string.IsNullOrWhiteSpace(directory)
        && Environment.GetEnvironmentVariable("SAINTCOINACH_DEFINITION_REPO")
            is { Length: > 0 } repo
            ? new ReleaseOptions(
                repo,
                Environment.GetEnvironmentVariable("SAINTCOINACH_DEFINITION_PIN")
            )
            : null;

    /// <summary>Use the supplied directory or the embedded definitions without consulting process configuration.</summary>
    public static ARealmReversed OpenLocal(
        string? definitions,
        Language defaultLanguage,
        params GameClient[] clients
    ) => new(definitions, null, defaultLanguage, clients);

    public static ARealmReversed Open(
        ReleaseOptions options,
        Language defaultLanguage,
        params GameClient[] clients
    ) => new(null, options, defaultLanguage, clients);

    private ARealmReversed(
        string? definitions,
        ReleaseOptions? options,
        Language defaultLanguage,
        GameClient[] clients
    )
    {
        var releases = options == null ? null : new DefinitionReleases(options);
        var selections = new Dictionary<string, Dictionary<string, ReleasedSheet>>();
        if (releases != null)
            ReleaseWarnings = releases.Warnings;
        if (string.IsNullOrWhiteSpace(definitions))
        {
            DefinitionSource = releases == null ? "embedded" : $"Git ({releases.Status})";
            (Definitions, Snapshot) = DefinitionBundle.Load();
        }
        else
        {
            DefinitionSource = Path.GetFullPath(definitions);
            var warnings = new List<string>();
            (Definitions, Snapshot) = DefinitionBundle.ReadDirectory(
                DefinitionSource,
                clients.All(c => c.AllowPartialSheets) ? warnings.Add : null
            );
            if (warnings.Count > 0)
                ReleaseWarnings = ReleaseWarnings.Concat(warnings).ToArray();
        }

        var installations = new List<ClientInstallation>();
        Clients = installations.AsReadOnly();
        try
        {
            foreach (var client in clients)
            {
                var root = Path.GetFullPath(client.Path);
                var path = PackCollection.ResolveDataDirectory(root);
                var packs = new PackCollection(path);
                SheetSource source;
                try
                {
                    source = new SheetSource(this, packs, path, client);
                }
                catch
                {
                    packs.Dispose();
                    throw;
                }
                sources.Add(source);
                if (!string.IsNullOrWhiteSpace(client.DefinitionDirectory))
                {
                    var warnings = new List<string>();
                    source.UseLocalDefinitions(client.DefinitionDirectory, warnings);
                    if (warnings.Count > 0)
                        ReleaseWarnings = ReleaseWarnings.Concat(warnings).ToArray();
                }
                else if (releases != null)
                    source.SelectReleases(releases, selections);
                var installation = new ClientInstallation(source, client, defaultLanguage);
                installations.Add(installation);
                foreach (var language in installation.Languages)
                    if (!routes.TryAdd(language, installation.In(language)))
                        routes[language] = null;
            }
            Rules =
                releases?.ResolveRules()
                ?? XivRules.Load(
                    string.IsNullOrWhiteSpace(definitions)
                        ? AppContext.BaseDirectory
                        : DefinitionSource
                );
            if (Rules.Warning != null)
                ReleaseWarnings = ReleaseWarnings.Append(Rules.Warning).ToArray();
            if (routes.Count == 0)
                throw new ArgumentException("At least one client is required.", nameof(clients));
            var preferred =
                defaultLanguage == Language.None
                    ? routes.ContainsKey(Language.English)
                        ? Language.English
                        : routes.Keys.First()
                    : defaultLanguage;
            DefaultClient =
                installations.FirstOrDefault(c => c.Languages.Contains(preferred))
                ?? throw new NotSupportedException($"No client registered for {preferred}.");
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    internal void EnsureOpen() => ObjectDisposedException.ThrowIf(disposed, this);

    /// <summary>Resolve a unique edition. Use Clients to select between multiple builds.</summary>
    public ClientInstallation GetClient(ClientEdition edition)
    {
        EnsureOpen();
        var matches = Clients.Where(c => c.Edition == edition).ToArray();
        return matches.Length switch
        {
            1 => matches[0],
            0 => throw new KeyNotFoundException($"No {edition} client registered."),
            _ => throw new InvalidOperationException(
                $"Multiple {edition} installations. Select one from Clients by path or build."
            ),
        };
    }

    internal ExCollection Route(Language language)
    {
        if (TryRoute(language, out var data))
            return data;
        if (routes.ContainsKey(language))
            throw new InvalidOperationException(
                $"Multiple clients provide {language}. Select an installation from Clients."
            );
        throw new NotSupportedException($"No client registered for {language}.");
    }

    internal bool TryRoute(
        Language language,
        [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out ExCollection? data
    )
    {
        EnsureOpen();
        return routes.TryGetValue(language, out data) && data != null;
    }

    /// <summary>Union of populated rows from compatible non-benchmark installations.</summary>
    public MergedSheet<T> GetMergedSheet<T>()
        where T : TypedRecord, ISheetRow<T> =>
        GetMergedView<T, MergedSheet<T>>(static game => new MergedSheet<T>(game));

    public MergedSubrowSheet<T> GetMergedSubrowSheet<T>()
        where T : TypedRecord, ISubrow<T> =>
        GetMergedView<T, MergedSubrowSheet<T>>(static game => new MergedSubrowSheet<T>(game));

    private TView GetMergedView<T, TView>(Func<ARealmReversed, TView> create)
        where TView : class
    {
        EnsureOpen();
        return (TView)
            mergedSheets
                .GetOrAdd(
                    typeof(T),
                    static (_, state) => new Lazy<object>(() => state.create(state.game)),
                    (game: this, create)
                )
                .Value;
    }

    public string ClientPath(Language language) => GameData.In(language).Client.Path;

    public string LayoutSignature(Language language) =>
        GameData.In(language).Client.LayoutSignature;

    public IReadOnlyList<DefinitionCheck> CheckLayouts(Language language) =>
        GameData.In(language).Client.CheckLayouts();

    public IReadOnlyDictionary<int, string> PreviewNames(
        string name,
        Language language,
        Func<SheetLayout, SheetLayout, int[]> align
    ) => GameData.In(language).Source.PreviewNames(name, align);

    public void Dispose()
    {
        if (disposed)
            return;
        disposed = true;
        mergedSheets.Clear();
        foreach (var client in Clients)
            client.Clear();
        foreach (var source in sources)
            source.Reader.PackCollection.Dispose();
    }
}
