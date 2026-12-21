#nullable enable
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using SaintCoinach.Schema.Model;
using Parent = SaintCoinach.Ex.Variant2.DataRow;

namespace SaintCoinach.Ex;

public sealed class DefinedSheet
{
    private readonly ConcurrentDictionary<
        string,
        Lazy<Dictionary<int, List<(int Row, int? Sub)>>>
    > indexes = new();

    // One generated row type per physical sheet and language. Never shared across games.
    private object? typedView;

    internal T View<T>(Func<DefinedSheet, T> factory, bool subrows)
        where T : class
    {
        if (HasSubrows != subrows)
            throw new InvalidOperationException(
                $"{Name}: generated type and installed sheet have different row variants."
            );
        if (System.Threading.Volatile.Read(ref typedView) is T cached)
            return cached;
        var view = factory(this);
        return (T)(System.Threading.Interlocked.CompareExchange(ref typedView, view, null) ?? view);
    }

    #region Fields

    private readonly IDataSheet<IDataRow> data;
    internal readonly Binding Binding;
    public ExCollection GameData { get; }
    public Language DataLanguage => data.Language;

    #endregion
    #region Properties

    public bool IsInferred => Binding.Inferred;
    public string Name { get; }
    public Language Language => GameData.Language;
    public bool HasSubrows => data.Header.Variant == 2;
    public IEnumerable<int> Keys
    {
        get
        {
            GameData.EnsureOpen();
            return data.Keys;
        }
    }

    #endregion
    public bool HasField(string field) => Binding.Fields.ContainsKey(field);

    public bool HasPath(string path) => Binding.Contains(path);

    public int GetColumnIndex(string field) => Binding.Fields[field].Column;

    public bool IsIcon(string field) =>
        Binding.Fields.TryGetValue(field, out var f) && f.Converter.Kind == ConverterKind.Icon;

    public string? LinkTarget(string field) =>
        Binding.Fields.TryGetValue(field, out var f) && f.Converter.Kind == ConverterKind.Link
            ? f.Converter.Targets.FirstOrDefault()
            : null;

    public IEnumerable<string> Fields => Binding.Fields.Keys;

    internal DefinedSheet(ExCollection gameData, string name)
    {
        Name = name;
        GameData = gameData;
        Binding = gameData.Source.Bind(name);
        data = gameData.GetRawSheet(name);
    }

    public DefinedSheet In(Language language) => GameData.In(language).GetDefinedSheet(Name);

    public DefinedValue this[int id] => Get(id, null);
    public DefinedValue this[int id, int subId] => Get(id, subId);

    internal DefinedValue Get(int id, int? subId) =>
        TryGetRow(id, out var value, subId)
            ? value!
            : throw new KeyNotFoundException(
                $"{Name}#{id} subrow {subId} unavailable in {Language}."
            );

    public bool TryGetRow(int id, out DefinedValue? value, int? subId = null)
    {
        GameData.EnsureOpen();
        value = null;
        if (!data.ContainsRow(id))
            return false;
        var row = data[id];
        if (subId.HasValue)
        {
            if (row is not Parent parent || !parent.TryGetSubRow(subId.Value, out var sub))
                return false;
            row = sub;
        }
        value = new DefinedValue(this, row, id, subId, "");
        return true;
    }

    internal DefinedValue? Lookup(int key, string? index)
    {
        if (index == null)
            return TryGetRow(key, out var match) ? match : null;
        if (Binding.Find(index) is not { } field)
            return null;
        var map = indexes.GetOrAdd(index, _ => new(() => BuildIndex(field))).Value;
        if (!map.TryGetValue(key, out var matches))
            return null;
        var target = matches[^1];
        return Get(target.Row, target.Sub);
    }

    public IEnumerable<DefinedValue> LookupAll(int key, string? index = null)
    {
        GameData.EnsureOpen();
        if (index == null)
        {
            if (TryGetRow(key, out var row))
                yield return row!;
            yield break;
        }
        if (Binding.Find(index) is not { } field)
        {
            // Ingredients[].Item indexes all slots and returns each matching recipe once.
            int wildcard = index.IndexOf("[].", StringComparison.Ordinal);
            var array = wildcard < 0 ? index : index[..wildcard];
            var suffix = wildcard < 0 ? "" : index[(wildcard + 2)..];
            if (!Binding.Arrays.TryGetValue(array, out var slots))
                yield break;
            var fields = indexes.GetOrAdd(
                index,
                _ =>
                    new(() =>
                    {
                        var columns = slots
                            .Select(slot => Binding.Find(slot + suffix))
                            .OfType<FlatField>()
                            .ToArray();
                        return columns.Length == 0 ? new() : BuildIndex(columns);
                    })
            );
            var rows = fields.Value;
            if (rows.TryGetValue(key, out var hits))
                foreach (var hit in hits)
                    yield return Get(hit.Row, hit.Sub);
            yield break;
        }
        var map = indexes.GetOrAdd(index, _ => new(() => BuildIndex(field))).Value;
        if (map.TryGetValue(key, out var matches))
            foreach (var target in matches)
                yield return Get(target.Row, target.Sub);
    }

    internal bool AllowsZero(FlatField field) =>
        field.Converter.Kind == ConverterKind.Link
        && field.Converter.Targets.Count == 1
        && GameData.Rules.Lookup("zeroLinks", Name + "." + field.Name)
            == field.Converter.Targets[0];

    private Dictionary<int, List<(int, int?)>> BuildIndex(params FlatField[] fields)
    {
        var map = new Dictionary<int, List<(int, int?)>>();
        var includeZero = fields.Length == 1 && AllowsZero(fields[0]);
        foreach (var id in Keys)
        {
            var root = this[id];
            IEnumerable<DefinedValue> entries = HasSubrows ? root.Subrows : [root];
            foreach (var entry in entries)
            foreach (var field in fields)
                if (
                    DefinedValue.Key(entry.Row.GetRaw(field.Column)) is int key
                    && (key > 0 || includeZero)
                )
                {
                    if (!map.TryGetValue(key, out var rows))
                        map[key] = rows = [];
                    if (rows.Count == 0 || rows[^1] != (id, entry.SubId))
                        rows.Add((id, entry.SubId));
                }
        }
        return map;
    }
}
