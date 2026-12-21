#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using SaintCoinach.Schema.Model;
using SaintCoinach.Xiv;
using Parent = SaintCoinach.Ex.Variant2.DataRow;

namespace SaintCoinach.Ex;

public readonly record struct IconReference(int Id)
{
    public string Path => Imaging.IconHelper.PathFor(Id);
}

public readonly record struct Byte4(byte A, byte B, byte C, byte D);

/// <summary>A row, subrow, object, array or scalar. Language changes rebind the complete logical path.</summary>
public sealed class DefinedValue
{
    public DefinedSheet Sheet { get; }
    public int RowId { get; }
    public int? SubId { get; }
    public string Path { get; }
    internal IDataRow Row { get; }

    internal MergedSources? Merged { get; }

    internal DefinedValue(
        DefinedSheet sheet,
        IDataRow row,
        int id,
        int? sub,
        string path,
        MergedSources? merged = null
    ) => (Sheet, Row, RowId, SubId, Path, Merged) = (sheet, row, id, sub, path, merged);

    public DefinedValue this[string field] => At(Sheet.Binding.Child(Path, field));
    public DefinedValue this[int index] => At($"{Path}[{index}]");
    public DefinedValue this[Language language] => In(language);

    public DefinedValue In(Language language) =>
        In(Merged?.Find(language)?.GameData ?? Sheet.GameData.In(language));

    public DefinedValue In(ExCollection target)
    {
        Sheet.GameData.EnsureOpen();
        if (target == Sheet.GameData)
            return this;
        var other = target.GetDefinedSheet(Sheet.Name);
        if (other.HasSubrows != Sheet.HasSubrows)
            throw new InvalidOperationException(
                $"{Sheet.Name} row variant differs across clients."
            );
        return other.Get(RowId, SubId).At(Path);
    }

    internal bool HasText(string name) => !Row.ReadStringBytes(Sheet.GetColumnIndex(name)).IsEmpty;

    internal int? ReadKey(string name)
    {
        Sheet.GameData.EnsureOpen();
        var path = Sheet.Binding.Child(Path, name);
        return Sheet.Binding.Fields.TryGetValue(path, out var field)
            ? Key(Row.GetRaw(field.Column))
            : null;
    }

    internal int ReadLinkId(string name)
    {
        var key = ReadKey(name);
        if (key == null && !Sheet.HasField(Sheet.Binding.Child(Path, name)))
            throw new KeyNotFoundException(
                $"{Sheet.Name}.{name} is not defined for {Sheet.GameData.Client.Path}."
            );
        return key ?? 0;
    }

    internal T ReadField<T>(string name, Func<IDataRow, int, T> read)
    {
        Sheet.GameData.EnsureOpen();
        var path = Sheet.Binding.Child(Path, name);
        if (
            Sheet.Binding.Fields.TryGetValue(path, out var field)
            && field.Converter.Kind == ConverterKind.None
        )
            return read(Row, field.Column);
        return At(path).Read<T>();
    }

    public bool TryIn(
        Language language,
        [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out DefinedValue? translated
    )
    {
        translated = null;
        return Sheet.GameData.TryIn(language, out var data) && TryIn(data, out translated);
    }

    public bool TryIn(
        ExCollection data,
        [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out DefinedValue? translated
    )
    {
        Sheet.GameData.EnsureOpen();
        translated = null;
        if (!data.CanReadSheet(Sheet.Name))
            return false;
        var other = data.GetDefinedSheet(Sheet.Name);
        if (
            other.HasSubrows != Sheet.HasSubrows
            || !other.Binding.Contains(Path)
            || !other.TryGetRow(RowId, out var target, SubId)
        )
            return false;
        translated = target!.At(Path);
        return true;
    }

    private DefinedValue At(string path)
    {
        Sheet.GameData.EnsureOpen();
        if (path.Length == 0)
            return this;
        if (Row is Parent)
            throw new InvalidOperationException($"Select a subrow of {Sheet.Name}#{RowId} first.");
        if (!Sheet.Binding.Contains(path))
            throw new KeyNotFoundException($"{Sheet.Name}.{path} not defined in {Sheet.Language}.");
        return new DefinedValue(Sheet, Row, RowId, SubId, path, Merged);
    }

    public IEnumerable<DefinedValue> Subrows =>
        Row is Parent parent
            ? parent.SubRowKeys.Select(id => Sheet[RowId, id])
            : throw new InvalidOperationException("A subrow group is required.");
    private string[] ElementPaths =>
        Sheet.Binding.Arrays.TryGetValue(Path, out var indices)
            ? indices
            : throw new InvalidOperationException($"{Sheet.Name}.{Path} is not an array.");
    public int Count => ElementPaths.Length;

    internal DefinedValue ElementAt(int ordinal) => At(ElementPaths[ordinal]);

    #region Properties

    public IEnumerable<DefinedValue> Elements => ElementPaths.Select(At);
    private FlatField Field =>
        Sheet.Binding.Fields.TryGetValue(Path, out var scalar)
            ? scalar
            : throw new InvalidOperationException($"{Sheet.Name}.{Path} is not a scalar.");
    public int Column => Field.Column;
    public object Raw
    {
        get
        {
            Sheet.GameData.EnsureOpen();
            return Row.GetRaw(Column);
        }
    }
    public object Value => ConvertValue(Field, Raw);
    public DefinedValue? Link => Value as DefinedValue;

    #endregion
    /// <summary>Project a resolved dynamic link onto its generated row type.</summary>
    public T? AsRow<T>()
        where T : TypedRecord, ISheetType<T> =>
        Path.Length == 0 && Row is not Parent && Sheet.Name == T.SheetName ? T.Create(this) : null;

    public IEnumerable<T>? AsSubrows<T>()
        where T : TypedRecord, ISubrow<T> =>
        Path.Length == 0 && Row is Parent && Sheet.Name == T.SheetName
            ? Subrows.Select(T.Create)
            : null;

    public T Read<T>()
    {
        var value = Value;
        if (value is T result)
            return result;
        if (typeof(T) == typeof(string) && value is Text.XivString text)
            return (T)(object)text.ToString();
        throw new InvalidCastException($"{Sheet.Name}.{Path} cannot be read as {typeof(T).Name}.");
    }

    public DefinedValue? DefaultField =>
        Row is not Parent && Sheet.Binding.DefaultColumn is { } name ? At(name) : null;

    internal static int? Key(object raw) =>
        raw switch
        {
            byte b => b,
            sbyte b when b >= 0 => b,
            ushort u => u,
            short s when s >= 0 => s,
            uint u when u <= int.MaxValue => (int)u,
            int i when i >= 0 => i,
            ulong u when u <= int.MaxValue => (int)u,
            long l when l is >= 0 and <= int.MaxValue => (int)l,
            _ => null,
        };

    private object ConvertValue(FlatField field, object raw)
    {
        var converter = field.Converter;
        if (converter.Kind == ConverterKind.None)
            return raw;
        if (converter.Kind is ConverterKind.Quad or ConverterKind.ModelId && raw is ulong or long)
            return Quad.FromValue(raw);
        if (converter.Kind is ConverterKind.Byte4 or ConverterKind.Color && raw is uint or int)
        {
            uint n = raw is uint u ? u : unchecked((uint)(int)raw);
            if (converter.Kind == ConverterKind.Color)
                return System.Drawing.Color.FromArgb(unchecked((int)(n | 0xff000000u)));
            return unchecked(new Byte4((byte)n, (byte)(n >> 8), (byte)(n >> 16), (byte)(n >> 24)));
        }
        if (Key(raw) is not int key)
            return raw;
        if (key == 0 && !Sheet.AllowsZero(field))
            return raw;
        switch (converter.Kind)
        {
            case ConverterKind.Icon when key <= 999999:
                return new IconReference(key);
            case ConverterKind.Link:
                return Lookup(converter.Targets, key) ?? raw;
            case ConverterKind.Generic:
                return Lookup(Sheet.GameData.Source.GenericTargets, key, generic: true) ?? raw;
            case ConverterKind.Tomestone:
                var data = Sheet.GameData;
                var currency = data.TryGetSheet<TomestonesItem>()
                    ?.Definition.Lookup(key, nameof(TomestonesItem.Tomestones));
                if (currency?.Sheet.HasField(nameof(TomestonesItem.Item)) == true)
                    return currency[nameof(TomestonesItem.Item)].Value;
                return data.TryGetSheet<Item>()?.GetOrDefault(key)?.Source ?? raw;
            case ConverterKind.Conditional:
                int? selector = Sheet.Binding.Switches.TryGetValue(Column, out int col)
                    ? Key(Row.GetRaw(col))
                    : null;
                foreach (var c in converter.Cases)
                    if (
                        (c.Value == -1 || c.Value == selector)
                        && Lookup(c.Targets, key, c.KeyColumn, c.ProjectColumn) is { } hit
                    )
                        return hit;
                break;
        }
        return raw;
    }

    private object? Lookup(
        IEnumerable<string> targets,
        int key,
        string? index = null,
        string? project = null,
        bool generic = false
    )
    {
        var source = Sheet.GameData.Source;
        foreach (var target in targets)
        {
            if (!source.CanRead(target))
                continue;
            if (generic && !source.Bind(target).GenericTarget)
                continue;
            var sheet = Sheet.GameData.GetDefinedSheet(target);
            var match = sheet.Lookup(key, index);
            if (match == null)
                continue;
            if (project == null)
                return match;
            if (sheet.Binding.Find(project) is not { } field || match.Row is Parent)
                continue;
            var projected = match.At(field.Name!);
            // Project one hop only. Conditional projection chains may point back to this field.
            return field.Converter.Kind == ConverterKind.Link ? projected.Value : projected.Raw;
        }
        return null;
    }
}
