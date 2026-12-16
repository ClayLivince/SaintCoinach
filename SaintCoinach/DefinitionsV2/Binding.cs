#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using SaintCoinach.Schema.Model;

namespace SaintCoinach.Definitions;

internal sealed class Binding
{
    internal readonly Dictionary<string, FlatField> Fields = new(StringComparer.Ordinal);
    internal readonly Dictionary<string, int[]> Arrays = new(StringComparer.Ordinal);
    private readonly HashSet<string> objects = new(StringComparer.Ordinal) { "" };
    private readonly Dictionary<string, FlatField> aliases = new(StringComparer.Ordinal);
    internal readonly Dictionary<int, int> Switches = new();
    internal string? DefaultColumn { get; }

    internal Binding(string name, SheetVersion version)
    {
        DefaultColumn = version.DefaultColumn;
        var byColumn = DefinitionResolver.ToFlat(name, version, "v2");
        var arrays = new Dictionary<string, SortedSet<int>>(StringComparer.Ordinal);
        foreach (var field in byColumn.Fields.Values)
        {
            var path = field.Name!;
            if (!Fields.TryAdd(path, field))
                throw new InvalidDataException($"{name}: ambiguous field {path}.");
            for (int i = 0; i < path.Length; i++)
            {
                if (path[i] == '.') objects.Add(path[..i]);
                if (path[i] != '[') continue;
                int end = path.IndexOf(']', i + 1);
                if (end < 0 || !int.TryParse(path.AsSpan(i + 1, end - i - 1), out var index)) continue;
                var prefix = path[..i];
                if (!arrays.TryGetValue(prefix, out var indices)) arrays.Add(prefix, indices = new());
                indices.Add(index);
                i = end;
            }
        }
        foreach (var pair in arrays) Arrays.Add(pair.Key, pair.Value.ToArray());

        var sources = version.AliasSources.Select(a => DefinitionResolver.AliasFlat(name, version, a)).ToArray();
        foreach (var alias in sources)
            foreach (var entry in alias.Fields.Values)
                if (entry.Name != null && byColumn[entry.Column] is { } field)
                    aliases.TryAdd(entry.Name, field);

        foreach (var field in Fields.Values)
        {
            if (field.Converter.SwitchColumn is not { } selector) continue;
            var target = Fields.GetValueOrDefault(selector) ?? Sibling(field.Name, selector);
            foreach (var alias in sources)
            {
                if (target != null) break;
                target = Sibling(alias[field.Column]?.Name, selector) ?? aliases.GetValueOrDefault(selector);
            }
            if (target != null) Switches[field.Column] = target.Column;
        }
    }

    private FlatField? Sibling(string? path, string selector)
    {
        int dot = path?.LastIndexOf('.') ?? -1;
        return dot < 0 ? null : Find(path![..(dot + 1)] + selector);
    }

    internal FlatField? Find(string name) => Fields.GetValueOrDefault(name) ?? aliases.GetValueOrDefault(name);
    internal bool Contains(string path) => Fields.ContainsKey(path) || objects.Contains(path) || Arrays.ContainsKey(path);
}
