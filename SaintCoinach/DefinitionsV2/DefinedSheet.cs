#nullable enable
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using SaintCoinach.Ex;
using SaintCoinach.Schema.Model;
using Parent = SaintCoinach.Ex.Variant2.DataRow;

namespace SaintCoinach.Definitions;

public sealed class DefinedSheet
{
    private readonly ConcurrentDictionary<string, Lazy<Dictionary<int, List<(int Row, int? Sub)>>>> indexes = new();
    private readonly IDataSheet<IDataRow> data;
    internal readonly Binding Binding;
    internal readonly DefinitionGame.Source Source;
    public string Name { get; }
    public Language Language { get; }
    public bool HasSubrows => data.Header.Variant == 2;
    public IEnumerable<int> Keys { get { Source.Game.EnsureOpen(); return data.Keys; } }
    public IEnumerable<string> Fields => Binding.Fields.Keys;

    internal DefinedSheet(DefinitionGame.Source source, string name, Language language)
    {
        Name = name;
        Source = source;
        Language = language;
        Binding = source.Bind(name);
        data = source.Excel.GetSheet(name, language);
    }

    public DefinedSheet In(Language language) => Source.Game.GetSheet(Name, language);
    public DefinedValue this[int id] => Get(id, null);
    public DefinedValue this[int id, int subId] => Get(id, subId);

    internal DefinedValue Get(int id, int? subId) =>
        TryGetRow(id, out var value, subId) ? value! :
            throw new KeyNotFoundException($"{Name}#{id} subrow {subId} unavailable in {Language}.");

    public bool TryGetRow(int id, out DefinedValue? value, int? subId = null)
    {
        Source.Game.EnsureOpen();
        value = null;
        if (!data.ContainsRow(id)) return false;
        var row = data[id];
        if (subId.HasValue)
        {
            if (row is not Parent parent || !parent.TryGetSubRow(subId.Value, out var sub)) return false;
            row = sub;
        }
        value = new DefinedValue(this, row, id, subId, "");
        return true;
    }

    internal DefinedValue? Lookup(int key, string? index)
    {
        if (index == null) return TryGetRow(key, out var match) ? match : null;
        if (Binding.Find(index) is not { } field) return null;
        var map = indexes.GetOrAdd(index, _ => new(() => BuildIndex(field))).Value;
        if (!map.TryGetValue(key, out var matches)) return null;
        var target = matches[^1];
        return Get(target.Row, target.Sub);
    }

    public IEnumerable<DefinedValue> LookupAll(int key, string? index = null)
    {
        Source.Game.EnsureOpen();
        if (index == null)
        {
            if (TryGetRow(key, out var row)) yield return row!;
            yield break;
        }
        if (Binding.Find(index) is not { } field)
        {
            if (!Binding.Arrays.TryGetValue(index, out var slots)) yield break;
            var rows = indexes.GetOrAdd(index, _ => new(() =>
                BuildIndex(slots.Select(i => Binding.Find($"{index}[{i}]")).OfType<FlatField>().ToArray()))).Value;
            if (rows.TryGetValue(key, out var hits))
                foreach (var hit in hits) yield return Get(hit.Row, hit.Sub);
            yield break;
        }
        var map = indexes.GetOrAdd(index, _ => new(() => BuildIndex(field))).Value;
        if (map.TryGetValue(key, out var matches))
            foreach (var target in matches) yield return Get(target.Row, target.Sub);
    }

    internal bool AllowsZero(FlatField field) =>
        field.Converter.Kind == ConverterKind.Link && field.Converter.Targets.Count == 1 &&
        Source.Game.Rules.Lookup("zeroLinks", Name + "." + field.Name) == field.Converter.Targets[0];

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
                if (DefinedValue.Key(entry.Row.GetRaw(field.Column)) is int key && (key > 0 || includeZero))
                {
                    if (!map.TryGetValue(key, out var rows)) map[key] = rows = [];
                    if (rows.Count == 0 || rows[^1] != (id, entry.SubId)) rows.Add((id, entry.SubId));
                }
        }
        return map;
    }
}
