#nullable enable

namespace SaintCoinach.Ex;

public interface ISheetType<T>
    where T : TypedRecord
{
    internal static abstract string SheetName { get; }
    internal static abstract T Create(DefinedValue source);
    internal static virtual bool IsEmpty(DefinedValue source) => source.Row.IsEmptyPlaceholder();
}

public interface ISheetRow<T> : ISheetType<T>
    where T : TypedRecord { }

public interface ISubrow<T> : ISheetType<T>
    where T : TypedRecord { }
