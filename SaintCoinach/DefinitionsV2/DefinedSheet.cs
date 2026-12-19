#nullable enable
using System;
using System.IO;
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
    // One generated row type per physical sheet and language. Never shared across games.
    private object? typedView;
    internal T View<T>(Func<DefinedSheet, T> factory, bool subrows) where T : class
    {
        if (HasSubrows != subrows)
            throw new InvalidOperationException($"{Name}: generated type and installed sheet have different row variants.");
        if (System.Threading.Volatile.Read(ref typedView) is T cached) return cached;
        var view = factory(this);
        return (T)(System.Threading.Interlocked.CompareExchange(ref typedView, view, null) ?? view);
    }

    private readonly IDataSheet<IDataRow> data;
    internal readonly Binding Binding;
    internal readonly DefinitionGame.Source Source;
    public bool IsInferred => Binding.Inferred;
    public string Name { get; }
    public Language Language { get; }
    public bool HasSubrows => data.Header.Variant == 2;
    public IEnumerable<int> Keys { get { Source.Game.EnsureOpen(); return data.Keys; } }
    public int GetColumnIndex(string field) => Binding.Fields[field].Column;
    public bool IsIcon(string field) => Binding.Fields.TryGetValue(field,out var f) && f.Converter.Kind==ConverterKind.Icon;
    public string? LinkTarget(string field) => Binding.Fields.TryGetValue(field,out var f) && f.Converter.Kind==ConverterKind.Link
        ? f.Converter.Targets.FirstOrDefault() : null;
    public IEnumerable<string> Fields => Binding.Fields.Keys;

    internal DefinedSheet(DefinitionGame.Source source, string name, Language language)
    {
        Name = name;
        Source = source;
        Language = language;
        Binding = source.Bind(name);
        data = source.Excel.GetSheet(name, source.Excel.AllowPartialSheets ? source.Excel.AvailableLanguage(source.Excel.GetHeader(name),language) : language);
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
            // Ingredients[].Item indexes all slots and returns each matching recipe once.
            int wildcard = index.IndexOf("[].", StringComparison.Ordinal);
            var array = wildcard < 0 ? index : index[..wildcard];
            var suffix = wildcard < 0 ? "" : index[(wildcard + 2)..];
            if (!Binding.Arrays.TryGetValue(array, out var slots)) yield break;
            var fields = indexes.GetOrAdd(index, _ => new(() =>
            {
                var columns = slots.Select(slot => Binding.Find(slot + suffix)).OfType<FlatField>().ToArray();
                return columns.Length == 0 ? new() : BuildIndex(columns);
            }));
            var rows = fields.Value;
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

    public static (IDataSheet<IDataRow> Data,DefinedSheet? Definition,Dictionary<int,string> Names,string Status) Bind(DefinitionGame game, Language languageRequested, string name, Action<string>? log = null)
    {
        var excel = game.GetExcel(languageRequested);
        var physical = excel.GetSheet(name);
        var language = excel.AvailableLanguage(physical.Header, languageRequested);
        var data = excel.GetSheet(name, language);
        DefinedSheet? defined=null;
        string Status;
        var names = new Dictionary<int, string>();
        try
        {
            var check = game.CheckSheet(name, languageRequested);
            Status = check.Status.ToString();
            if (game.CanReadSheet(name,languageRequested))
            {
                defined = game.GetSheet(name,languageRequested);
                foreach (var field in defined.Fields) names.TryAdd(defined.GetColumnIndex(field), field);
                if(defined.IsInferred)Status+=$" · {names.Count} inferred fields (~)";
            }
        }
        catch (Exception e) when (e is not (OperationCanceledException or OutOfMemoryException))
        {
            Status = "Raw columns · " + e.Message;
            log?.Invoke($"{name}: {e.Message}");
        }
        if (language != Language.None && language != languageRequested) Status += $" · {language} fallback";
        return (data,defined,names,Status);
    }

    public sealed class FieldsByName
    {
        readonly IDataSheet<IDataRow> data;
        readonly Dictionary<string,int> fields=[];
        readonly string name,status;
        readonly HashSet<string> logged=[];
        public bool Suggested {get;}
        readonly Action<string>? log;
        public FieldsByName(DefinitionGame game,Language language,string name,Action<string>? log=null)
        {
            this.name=name;
            this.log=log;
            var binding=Bind(game,language,name,log);
            data=binding.Data;
            status=binding.Status;
            Suggested=binding.Definition?.IsInferred!=false;
            foreach(var (index,label) in binding.Names)fields.TryAdd(label,index);
        }
        public void RequireAny(params string[] keys)
        {
            if(!keys.Any(fields.ContainsKey))
                throw new InvalidDataException($"{name}: cannot locate {string.Join(" / ",keys)} ({status}).");
        }
        public IEnumerable<int> Keys=>data.Keys;
        public string Read(int id,string key)
        {
            if(!fields.TryGetValue(key,out int index)||!data.ContainsRow(id))return "";
            try{return data[id].GetRaw(index)?.ToString()?.Trim()??"";}
            catch(Exception ex) when(ex is InvalidDataException or IOException or ArgumentOutOfRangeException or IndexOutOfRangeException)
            {
                if(logged.Add(key))log?.Invoke($"{name}.{key} #{id}: {ex.Message}");
                return "";
            }
        }
        public int Id(int id,string key)=>int.TryParse(Read(id,key),out int n)?n:0;
    }
}
