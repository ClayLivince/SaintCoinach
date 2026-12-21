#nullable enable
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Linq;

namespace SaintCoinach.Ex;

public sealed class TypedSheet<T> : IEnumerable<T>
    where T : TypedRecord, ISheetRow<T>
{
    private readonly DefinedSheet sheet;

    internal TypedSheet(DefinedSheet sheet) => this.sheet = sheet;

    public DefinedSheet Definition => sheet;

    #region Properties

    public T this[int id] => T.Create(sheet[id]);
    public IEnumerable<int> Keys => sheet.Keys;
    public bool IsInferred => sheet.IsInferred;

    #endregion
    public TypedSheet<T> In(Language language) => sheet.GameData.In(language).GetSheet<T>();

    public T? GetOrDefault(int id) => TryGetRow(id, out var row) ? row : null;

    public bool TryGetRow(int id, [NotNullWhen(true)] out T? row)
    {
        row = sheet.TryGetRow(id, out var value) ? T.Create(value!) : null;
        return row != null;
    }

    public IEnumerable<T> LookupAll(int key, string? index = null) =>
        sheet.LookupAll(key, index).Select(T.Create);

    public IEnumerator<T> GetEnumerator() => Keys.Select(id => this[id]).GetEnumerator();

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
}
