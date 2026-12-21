#nullable enable
using System.Collections.Generic;
using System.Linq;

namespace SaintCoinach.Ex;

/// <summary>Base for generated rows, subrows and nested field groups bound to a language view.</summary>
public abstract class TypedRecord
{
    protected TypedRecord(DefinedValue source) => Source = source;

    #region Properties

    public DefinedValue Source { get; }
    public ExCollection GameData => Source.Sheet.GameData;
    public bool IsInferred => Source.Sheet.IsInferred;
    public int RowId => Source.RowId;
    public int? SubId => Source.SubId;

    #endregion

    /// <summary>Test whether this installation defines a logical field or group at this path.</summary>
    public bool HasField(string name) =>
        Source.Sheet.HasPath(Source.Sheet.Binding.Child(Source.Path, name));

    public override string ToString()
    {
        if (Source.Path.Length == 0 && Source.DefaultField is { } display)
        {
            // Follow at most one display link so cyclic references cannot recurse.
            var linked = display.Link?.DefaultField;
            return (linked ?? display).Raw.ToString() ?? "";
        }
        var key = SubId.HasValue ? $"{RowId}.{SubId}" : RowId.ToString();
        return Source.Path.Length == 0
            ? $"{Source.Sheet.Name}#{key}"
            : $"{Source.Sheet.Name}#{key}.{Source.Path}";
    }
}

/// <summary>Generated top-level rows retain the concrete type when projected across clients.</summary>
public abstract class TypedRecord<T>(DefinedValue source) : TypedRecord(source)
    where T : TypedRecord, ISheetType<T>
{
    public bool IsEmpty
    {
        get
        {
            GameData.EnsureOpen();
            return T.IsEmpty(Source);
        }
    }

    private IEnumerable<DefinedSheet> Languages => Source.Merged?.Localizations ?? [Source.Sheet];

    private IEnumerable<DefinedSheet> Clients => Source.Merged?.Variants ?? [Source.Sheet];

    public IEnumerable<Language> AvailableLanguages => Languages.Select(sheet => sheet.Language);
    public IEnumerable<ClientInstallation> AvailableClients =>
        Clients.Select(sheet => sheet.GameData.Client);
    public IEnumerable<T> Localizations => Languages.Select(Project);
    public IEnumerable<T> Variants => Clients.Select(Project);

    private T Project(DefinedSheet sheet) => T.Create(sheet.Get(RowId, SubId));
}
