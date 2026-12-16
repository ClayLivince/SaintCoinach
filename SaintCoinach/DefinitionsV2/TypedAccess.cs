#nullable enable
using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using SaintCoinach.Ex;
using SaintCoinach.Text;

namespace SaintCoinach.Definitions;

public readonly struct LocalizedText(DefinedValue source)
{
    public XivString RichText => source.Read<XivString>();
    public string this[Language language] => source.In(language).Read<string>();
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
        if (!source.TryIn(language, out var translated)) return false;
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

public sealed class FieldArray<T>(DefinedValue source, Func<DefinedValue,T> create) : IReadOnlyList<T>
{
    public int Count => source.Count;
    public T this[int index] => (uint)index < (uint)Count ? create(source[index]) :
        throw new ArgumentOutOfRangeException(nameof(index));
    public IEnumerator<T> GetEnumerator() => source.Elements.Select(create).GetEnumerator();
    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
}
