#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using SaintCoinach.Schema.Model;

namespace SaintCoinach.Ex;

internal sealed class Binding
{
    #region Fields

    internal readonly Dictionary<string, FlatField> Fields = new(StringComparer.Ordinal);
    internal readonly Dictionary<string, string[]> Arrays = new(StringComparer.Ordinal);
    private readonly Dictionary<(string Parent, string Field), string> children = new();

    #endregion
    internal string Child(string parent, string field) =>
        parent.Length == 0 ? field
        : children.TryGetValue((parent, field), out var path) ? path
        : parent + "." + field;

    private readonly HashSet<string> objects = new(StringComparer.Ordinal) { "" };
    private readonly Dictionary<string, FlatField> aliases = new(StringComparer.Ordinal);
    internal readonly Dictionary<int, int> Switches = new();

    #region Properties

    internal string? DefaultColumn { get; }

    internal bool Inferred { get; }
    internal bool GenericTarget { get; }

    #endregion
    internal Binding(string name, SheetVersion version, int[]? mapping = null)
    {
        Inferred = mapping != null;
        GenericTarget = version.IsGenericReferenceTarget;
        var original = new Dictionary<int, FlatField>();
        var byColumn = DefinitionResolver.ToFlat(name, version, "v2");
        var arrays = new Dictionary<string, SortedSet<int>>(StringComparer.Ordinal);
        foreach (var source in byColumn.Fields.Values)
        {
            if (
                mapping != null
                && ((uint)source.Column >= mapping.Length || mapping[source.Column] < 0)
            )
                continue;
            var field = mapping == null ? source : source with { Column = mapping[source.Column] };
            original[source.Column] = field;
            var path = field.Name!;
            if (!Fields.TryAdd(path, field))
                throw new InvalidDataException($"{name}: ambiguous field {path}.");
            for (int i = 0; i < path.Length; i++)
            {
                if (path[i] == '.')
                    objects.Add(path[..i]);
                if (path[i] != '[')
                    continue;
                int end = path.IndexOf(']', i + 1);
                if (end < 0 || !int.TryParse(path.AsSpan(i + 1, end - i - 1), out var index))
                    continue;
                var prefix = path[..i];
                if (!arrays.TryGetValue(prefix, out var indices))
                    arrays.Add(prefix, indices = new());
                indices.Add(index);
                i = end;
            }
        }
        if (version.DefaultColumn is { } defaultName && Contains(defaultName))
            DefaultColumn = defaultName;
        // Share canonical paths across rows. Sparse logical indices need not start at zero.
        foreach (var (prefix, indices) in arrays)
            Arrays.Add(prefix, indices.Select(i => $"{prefix}[{i}]").ToArray());
        foreach (var path in Fields.Keys.Concat(objects).Concat(Arrays.Keys))
        {
            int dot = path.LastIndexOf('.');
            if (dot >= 0)
                children.TryAdd((path[..dot], path[(dot + 1)..]), path);
        }

        var sources = version
            .AliasSources.Select(a => DefinitionResolver.AliasFlat(name, version, a))
            .ToArray();
        foreach (var alias in sources)
        foreach (var entry in alias.Fields.Values)
            if (entry.Name != null && original.TryGetValue(entry.Column, out var field))
                aliases.TryAdd(entry.Name, field);

        foreach (var (oldIndex, field) in original)
        {
            if (field.Converter.SwitchColumn is not { } selector)
                continue;
            var target = Fields.GetValueOrDefault(selector) ?? Sibling(field.Name, selector);
            foreach (var alias in sources)
            {
                if (target != null)
                    break;
                target =
                    Sibling(alias[oldIndex]?.Name, selector) ?? aliases.GetValueOrDefault(selector);
            }
            if (target != null)
                Switches[field.Column] = target.Column;
        }
    }

    private FlatField? Sibling(string? path, string selector)
    {
        int dot = path?.LastIndexOf('.') ?? -1;
        return dot < 0 ? null : Find(path![..(dot + 1)] + selector);
    }

    internal FlatField? Find(string name) =>
        Fields.GetValueOrDefault(name) ?? aliases.GetValueOrDefault(name);

    internal bool Contains(string path) =>
        Fields.ContainsKey(path) || objects.Contains(path) || Arrays.ContainsKey(path);
}
