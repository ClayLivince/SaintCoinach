#nullable enable
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;

namespace SaintCoinach.Ex;

public readonly struct FieldArray<T>(DefinedValue source, Func<DefinedValue, T> create)
    : IReadOnlyList<T>
{
    #region Properties

    public int Count => source.Count;
    public T this[int index] =>
        (uint)index < (uint)Count
            ? create(source.ElementAt(index))
            : throw new ArgumentOutOfRangeException(nameof(index));

    #endregion
    public IEnumerator<T> GetEnumerator() => source.Elements.Select(create).GetEnumerator();

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
}
