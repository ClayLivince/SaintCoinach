#nullable enable
using System;
using System.Collections.Concurrent;
using SaintCoinach.Definitions;
using SaintCoinach.IO;
using SaintCoinach.Xiv;

namespace SaintCoinach.Ex;

/// <summary>A language-bound view of one client's sheets. The realm owns its resources.</summary>
public sealed class ExCollection
{
    private readonly ConcurrentDictionary<string, Lazy<DefinedSheet>> sheets = new(
        StringComparer.Ordinal
    );
    internal SheetSource Source => Client.Source;
    public ClientInstallation Client { get; }
    public Language Language { get; }
    public ExcelReader Reader
    {
        get
        {
            EnsureOpen();
            return Source.Reader;
        }
    }
    public PackCollection Packs => Reader.PackCollection;
    public XivRules Rules
    {
        get
        {
            EnsureOpen();
            return Source.Rules;
        }
    }
    public SheetCatalog Tables { get; }

    internal ExCollection(ClientInstallation client, Language language)
    {
        Client = client;
        Language = language;
        Tables = new SheetCatalog(this);
    }

    internal void EnsureOpen() => Source.Game.EnsureOpen();

    internal void Clear() => sheets.Clear();

    public ExCollection In(Language language) =>
        Client.TryIn(language, out var local) ? local : Source.Game.Route(language);

    internal bool TryIn(
        Language language,
        [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out ExCollection? data
    ) => Client.TryIn(language, out data) || Source.Game.TryRoute(language, out data);

    public DefinitionCheck CheckSheet<T>()
        where T : TypedRecord, ISheetType<T> => CheckSheet(T.SheetName);

    public DefinitionCheck CheckSheet(string name)
    {
        EnsureOpen();
        return Source.Inspect(name);
    }

    public bool CanReadSheet<T>()
        where T : TypedRecord, ISheetType<T> => CanReadSheet(T.SheetName);

    public bool CanReadSheet(string name)
    {
        EnsureOpen();
        return Source.CanRead(name);
    }

    public TypedSheet<T>? TryGetSheet<T>()
        where T : TypedRecord, ISheetRow<T> => CanReadSheet<T>() ? GetSheet<T>() : null;

    public TypedSubrowSheet<T>? TryGetSubrowSheet<T>()
        where T : TypedRecord, ISubrow<T> => CanReadSheet<T>() ? GetSubrowSheet<T>() : null;

    public TypedSheet<T> GetSheet<T>()
        where T : TypedRecord, ISheetRow<T> =>
        GetDefinedSheet<T>().View(static sheet => new TypedSheet<T>(sheet), false);

    public TypedSubrowSheet<T> GetSubrowSheet<T>()
        where T : TypedRecord, ISubrow<T> =>
        GetDefinedSheet<T>().View(static sheet => new TypedSubrowSheet<T>(sheet), true);

    public DefinedSheet GetDefinedSheet<T>()
        where T : TypedRecord, ISheetType<T> => GetDefinedSheet(T.SheetName);

    /// <summary>Resolve a runtime name, for example from a link, browser or export request.</summary>
    public DefinedSheet GetDefinedSheet(string name)
    {
        EnsureOpen();
        return sheets
            .GetOrAdd(
                name,
                static (key, data) => new Lazy<DefinedSheet>(() => new DefinedSheet(data, key)),
                this
            )
            .Value;
    }

    public IDataSheet<IDataRow> GetRawSheet<T>()
        where T : TypedRecord, ISheetType<T> => GetRawSheet(T.SheetName);

    /// <summary>Read physical columns even if no definition matches this installation.</summary>
    public IDataSheet<IDataRow> GetRawSheet(string name)
    {
        var reader = Reader;
        var actual = reader.AllowPartialSheets
            ? reader.AvailableLanguage(reader.GetHeader(name), Language)
            : Language;
        return reader.GetRawSheet(name, actual);
    }
}
