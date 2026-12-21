using SaintCoinach.Schema.GameData;
using SaintCoinach.Schema.Layout;

namespace SaintCoinach.Schema.Model;

/// <summary>Expands v2 definitions to per-column names and checks them against a layout.</summary>
public static class DefinitionResolver
{
    /// <summary>Per-column view of a version, using our flat names.</summary>
    public static FlatSheet ToFlat(string sheet, SheetVersion version, string source)
    {
        var fields = new Dictionary<int, FlatField>();
        var warnings = new List<string>();
        foreach (var (f, _, column, name) in version.FlatElements())
            if (
                !fields.TryAdd(
                    column,
                    new FlatField(column, name, f.Converter) { Comment = f.Comment }
                )
            )
                warnings.Add($"column {column} is covered by '{fields[column].Name}' and '{name}'");
        return new FlatSheet
        {
            Sheet = sheet,
            Source = source,
            DefaultColumn = version.DefaultColumn,
            IsGenericReferenceTarget = version.IsGenericReferenceTarget,
            DefinedColumnCount = fields.Count == 0 ? 0 : fields.Keys.Max() + 1,
            Fields = fields,
            Warnings = warnings,
        };
    }

    /// <summary>Per-column view of what another source (an alias key such as "legacy") calls each column.</summary>
    public static FlatSheet AliasFlat(string sheet, SheetVersion version, string aliasSource)
    {
        var fields = new Dictionary<int, FlatField>();
        foreach (var f in version.Fields)
        {
            f.Aliases.TryGetValue(aliasSource, out var alias);
            if (alias == null && !version.AliasSources.Contains(aliasSource))
                continue;
            var n = 0;
            foreach (var (index, column) in f.Elements())
            {
                var name = alias == null ? version.FlatName(f, index) : alias.NameAt(n, index);
                n++;
                if (name != null)
                    fields.TryAdd(column, new FlatField(column, name, ConverterInfo.None));
            }
        }
        if (version.ColumnAliases.TryGetValue(aliasSource, out var loose))
            foreach (var (column, name) in loose)
                fields.TryAdd(column, new FlatField(column, name, ConverterInfo.None));
        return new FlatSheet
        {
            Sheet = sheet,
            Source = "alias:" + aliasSource,
            DefinedColumnCount = fields.Count == 0 ? 0 : fields.Keys.Max() + 1,
            Fields = fields,
        };
    }

    /// <summary>Structural problems of a version on a given layout, as text. Empty when the version is consistent.</summary>
    public static List<string> Validate(string sheet, SheetVersion version, SheetLayout layout) =>
        ValidateDetailed(sheet, version, layout).Select(i => i.Message).ToList();

    /// <summary>Structural problems of a version on a given layout, with the column each one is about (if any).</summary>
    public static List<DefinitionIssue> ValidateDetailed(
        string sheet,
        SheetVersion version,
        SheetLayout layout
    )
    {
        var issues = new List<DefinitionIssue>();
        foreach (var field in version.Fields)
        {
            long count = 1;
            foreach (var dim in field.Repeat)
            {
                if (
                    dim.Count <= 0
                    || dim.Stride == 0
                    || (count *= dim.Count) > layout.Columns.Count
                )
                    return [new(field.Column, $"Invalid repeat in {field.Name}", Blocking: true)];
            }
        }
        var covered = new Dictionary<int, string>();
        foreach (var (_, _, column, name) in version.FlatElements())
            if (!covered.TryAdd(column, name))
                issues.Add(
                    new(
                        column,
                        $"column {column} is covered by '{covered[column]}' and '{name}'",
                        Blocking: true
                    )
                );
        var flat = ToFlat(sheet, version, "v2");

        // names: unique among the fields and objects of the same object
        var taken = new HashSet<(string?, string)>();
        foreach (var f in version.Fields)
        {
            if (string.IsNullOrWhiteSpace(f.Name))
                issues.Add(
                    new(f.Column, $"field at column {f.Column} has no name", Blocking: true)
                );
            else if (!taken.Add((f.Group, f.Name)))
                issues.Add(
                    new(
                        f.Column,
                        $"field name '{Path(f.Group, f.Name)}' is used more than once",
                        Blocking: true
                    )
                );
            if (f.Repeat.Any(r => r.Count <= 0 || r.Stride == 0))
                issues.Add(
                    new(f.Column, $"field '{f.Name}' has a repeat with count <= 0 or stride 0")
                );
            var types = f.Elements()
                .Where(e => e.Column >= 0 && e.Column < layout.Columns.Count)
                .Select(e => (e.Column, Type: layout.Columns[e.Column].Type))
                .ToList();
            var mixed = types.FindIndex(t => TypeKey(t.Type) != TypeKey(types[0].Type));
            if (mixed > 0)
                issues.Add(
                    new(
                        types[mixed].Column,
                        $"'{f.Name}' mixes column types: column {types[0].Column} is {types[0].Type.ToName()}, column {types[mixed].Column} is {types[mixed].Type.ToName()}",
                        Blocking: true
                    )
                );
            if (f.Group != null && version.FindGroup(f.Group) == null)
                issues.Add(
                    new(
                        f.Column,
                        $"field '{f.Name}' is in object '{f.Group}', which does not exist",
                        Blocking: true
                    )
                );
        }
        CheckGroups(version, version.Groups, null, [], taken, issues);
        foreach (
            var column in flat
                .Fields.Keys.Where(c => c < 0 || c >= layout.Columns.Count)
                .OrderBy(c => c)
        )
            issues.Add(
                new(
                    null,
                    $"column {column} ('{flat.Fields[column].Name}') is outside the layout ({layout.Columns.Count} columns)",
                    Blocking: true
                )
            );

        foreach (var (column, field) in flat.Fields.OrderBy(p => p.Key))
        {
            if (column < 0 || column >= layout.Columns.Count || field.Converter.AllTargets == null)
                continue;
            var type = layout.Columns[column].Type;
            if (!CanHoldKey(type))
                issues.Add(
                    new(
                        column,
                        $"column {column} ('{field.Name}') links to {string.Join('/', field.Converter.AllTargets)} but is {type.ToName()}",
                        Blocking: true
                    )
                );
        }

        if (
            version.DefaultColumn != null
            && !flat.Fields.Values.Any(f => f.Name == version.DefaultColumn)
        )
            issues.Add(new(null, $"default column '{version.DefaultColumn}' is not a field"));
        return issues;
    }

    private static string Path(string? group, string name) =>
        group == null ? name : $"{group}/{name}";

    private static void CheckGroups(
        SheetVersion version,
        List<GroupDefinition> groups,
        string? parent,
        List<GroupDefinition> chain,
        HashSet<(string?, string)> taken,
        List<DefinitionIssue> issues
    )
    {
        foreach (var g in groups)
        {
            var path = Path(parent, g.Name);
            if (string.IsNullOrWhiteSpace(g.Name))
                issues.Add(
                    new(null, $"an object in '{parent ?? "the row"}' has no name", Blocking: true)
                );
            else if (!taken.Add((parent, g.Name)))
                issues.Add(
                    new(
                        null,
                        $"'{path}' is the name of an object and of another field or object",
                        Blocking: true
                    )
                );
            if (g.IsArray)
            {
                if (g.Count <= 0 || string.IsNullOrEmpty(g.Var))
                    issues.Add(
                        new(
                            null,
                            $"array '{path}' needs a count above 0 and an index variable",
                            Blocking: true
                        )
                    );
                else if (chain.Any(c => c.IsArray && c.Var == g.Var))
                    issues.Add(
                        new(
                            null,
                            $"array '{path}' uses the index variable '{g.Var}' of an outer array",
                            Blocking: true
                        )
                    );
                else
                    foreach (
                        var f in version.Fields.Where(f =>
                            f.Group == path
                            || f.Group?.StartsWith(path + "/", StringComparison.Ordinal) == true
                        )
                    )
                    {
                        var dim = f.Repeat.FirstOrDefault(r => r.Var == g.Var);
                        if (dim == null)
                            issues.Add(
                                new(
                                    f.Column,
                                    $"'{f.Name}' is in the array '{path}' but has no dimension '{g.Var}' (a field in an array of objects repeats once per element)",
                                    Blocking: true
                                )
                            );
                        else if (dim.Count != g.Count)
                            issues.Add(
                                new(
                                    f.Column,
                                    $"array '{path}' has {g.Count} elements but '{f.Name}'.{g.Var} has {dim.Count}",
                                    Blocking: true
                                )
                            );
                    }
            }
            if (
                !version.Fields.Any(f =>
                    f.Group == path
                    || f.Group?.StartsWith(path + "/", StringComparison.Ordinal) == true
                )
            )
                issues.Add(new(null, $"object '{path}' is empty"));
            CheckGroups(version, g.Groups, path, [.. chain, g], taken, issues);
        }
    }

    public static string TypeKey(ColumnType type) =>
        type is ColumnType.Bool or >= ColumnType.PackedBool0 and <= ColumnType.PackedBool7
            ? "bool"
            : type.ToName();

    /// <summary>Whether a column of this type can hold a row key (links on bool/float/string are definition errors).</summary>
    public static bool CanHoldKey(ColumnType type) =>
        type
            is ColumnType.Int8
                or ColumnType.UInt8
                or ColumnType.Int16
                or ColumnType.UInt16
                or ColumnType.Int32
                or ColumnType.UInt32
                or ColumnType.Int64
                or ColumnType.UInt64;
}

/// <param name="Column">EXH column the issue is about, or null for sheet-level issues.</param>
/// <param name="Blocking">The definition is structurally broken (overlap, out of range, duplicate or empty name) and must not be saved.</param>
public sealed record DefinitionIssue(int? Column, string Message, bool Blocking = false);
