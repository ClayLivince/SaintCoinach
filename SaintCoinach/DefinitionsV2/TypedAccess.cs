#nullable enable
using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using SaintCoinach.Ex;
using SaintCoinach.Text;

namespace SaintCoinach.Definitions;

public readonly struct LocalizedText
{
    private readonly DefinedValue source;
    private readonly string? fieldName;
    public LocalizedText(DefinedValue source) => this.source = source;
    internal LocalizedText(DefinedValue parent, string fieldName) => (source, this.fieldName) = (parent, fieldName);
    private DefinedValue Value => fieldName == null ? source : source[fieldName];
    public XivString RichText => fieldName == null ? source.Read<XivString>() :
        source.ReadField(fieldName, PhysicalRowExtensions.ReadString);
    public string this[Language language] => language == source.Sheet.Language
        ? ToString() : Value.In(language).Read<string>();
    public string ChineseSimplified => this[Language.ChineseSimplified];
    public string TraditionalChinese => this[Language.TraditionalChinese];
    public string ChineseTraditional => this[Language.ChineseTraditional];
    public string Japanese => this[Language.Japanese];
    public string English => this[Language.English];
    public string German => this[Language.German];
    public string French => this[Language.French];
    public string Korean => this[Language.Korean];
    public override string ToString() => RichText.ToString();

    public bool TryGet(Language language, [NotNullWhen(true)] out string? text)
    {
        text = null;
        if (!Value.TryIn(language, out var translated)) return false;
        text = translated.Read<string>();
        return true;
    }
}

public abstract class TypedRecord
{
    protected TypedRecord(DefinedValue source) => Source = source;
    public DefinedValue Source { get; }
    public int RowId => Source.RowId;
    public int? SubId => Source.SubId;

    public override string ToString()
    {
        if (Source.Path.Length == 0 && Source.DefaultField is { } display)
        {
            // Follow at most one display link so cyclic references cannot recurse.
            var linked = display.Link?.DefaultField;
            return (linked ?? display).Raw.ToString() ?? "";
        }
        var key = SubId.HasValue ? $"{RowId}.{SubId}" : RowId.ToString();
        return Source.Path.Length == 0 ? $"{Source.Sheet.Name}#{key}" : $"{Source.Sheet.Name}#{key}.{Source.Path}";
    }
}

public sealed class TypedSheet<T>(DefinedSheet sheet, Func<DefinedValue, T> create) : IEnumerable<T> where T : TypedRecord
{
    public T this[int id] => create(sheet[id]);
    public IEnumerable<int> Keys => sheet.Keys;
    public TypedSheet<T> In(Language language) => new(sheet.In(language), create);
    public bool TryGetRow(int id, [NotNullWhen(true)] out T? row)
    {
        row = sheet.TryGetRow(id, out var value) ? create(value!) : null;
        return row != null;
    }
    public IEnumerator<T> GetEnumerator() => Keys.Select(id => this[id]).GetEnumerator();
    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
}

public sealed class TypedSubrowSheet<T>(DefinedSheet sheet, Func<DefinedValue, T> create) : IEnumerable<T> where T : TypedRecord
{
    public IEnumerable<int> Keys => sheet.Keys;
    public T this[int id, int subId] => create(sheet[id, subId]);
    public IEnumerable<T> this[int id] => sheet[id].Subrows.Select(create);
    public IEnumerable<T> GetOrEmpty(int id) =>
        sheet.TryGetRow(id, out var parent) ? parent!.Subrows.Select(create) : [];
    public TypedSubrowSheet<T> In(Language language) => new(sheet.In(language), create);
    public bool TryGetRow(int id, int subId, [NotNullWhen(true)] out T? row)
    {
        row = sheet.TryGetRow(id, out var value, subId) ? create(value!) : null;
        return row != null;
    }
    public IEnumerator<T> GetEnumerator() => Keys.SelectMany(id => this[id]).GetEnumerator();
    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
}

public readonly struct FieldArray<T>(DefinedValue source, Func<DefinedValue,T> create) : IReadOnlyList<T>
{
    public int Count => source.Count;
    public T this[int index] => (uint)index < (uint)Count ? create(source.ElementAt(index)) :
        throw new ArgumentOutOfRangeException(nameof(index));
    public IEnumerator<T> GetEnumerator() => source.Elements.Select(create).GetEnumerator();
    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
}

public sealed partial class DefinitionGame
{
    public TypedSheet<T> GetSheet<T>(Language? language = null) where T : TypedRecord, ISheetRow<T> =>
        GetSheet(T.SheetName, language).View(static s => new TypedSheet<T>(s, T.Create), false);

    public TypedSubrowSheet<T> GetSubrowSheet<T>(Language? language = null) where T : TypedRecord, ISubrow<T> =>
        GetSheet(T.SheetName, language).View(static s => new TypedSubrowSheet<T>(s, T.Create), true);
}

public interface ISheetRow<T> where T : TypedRecord
{
    internal static abstract string SheetName { get; }
    internal static abstract T Create(DefinedValue source);
}

public interface ISubrow<T> where T : TypedRecord
{
    internal static abstract string SheetName { get; }
    internal static abstract T Create(DefinedValue source);
}
