#nullable enable
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Linq;

namespace SaintCoinach.Ex;

public sealed class TypedSubrowSheet<T> : IEnumerable<T>
    where T : TypedRecord, ISubrow<T>
{
    private readonly DefinedSheet sheet;

    internal TypedSubrowSheet(DefinedSheet sheet) => this.sheet = sheet;

    public DefinedSheet Definition => sheet;

    #region Properties

    public IEnumerable<int> Keys => sheet.Keys;
    public bool IsInferred => sheet.IsInferred;
    public T this[int id, int subId] => T.Create(sheet[id, subId]);
    public IEnumerable<T> this[int id] => sheet[id].Subrows.Select(T.Create);

    #endregion
    public IEnumerable<T> GetOrEmpty(int id) =>
        sheet.TryGetRow(id, out var parent) ? parent!.Subrows.Select(T.Create) : [];

    public TypedSubrowSheet<T> In(Language language) =>
        sheet.GameData.In(language).GetSubrowSheet<T>();

    public bool TryGetRow(int id, int subId, [NotNullWhen(true)] out T? row)
    {
        row = sheet.TryGetRow(id, out var value, subId) ? T.Create(value!) : null;
        return row != null;
    }

    public IEnumerable<T> LookupAll(int key, string? index = null) =>
        index == null ? GetOrEmpty(key) : sheet.LookupAll(key, index).Select(T.Create);

    public IEnumerator<T> GetEnumerator() => Keys.SelectMany(id => this[id]).GetEnumerator();

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
}
