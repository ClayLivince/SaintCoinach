namespace SaintCoinach.Schema.Model;

/// <summary>
/// A v2 sheet definition file: one sheet, one or more versions keyed by layout fingerprint.
/// The loader computes the client's fingerprint for the sheet and picks the matching version.
/// </summary>
public sealed class SheetDefinition
{
    public string Sheet { get; set; } = "";
    public List<SheetVersion> Versions { get; set; } = [];

    public SheetVersion? FindVersion(uint fingerprint) =>
        Versions.FirstOrDefault(v => v.Fingerprints.Contains(fingerprint));
}

/// <summary>The definition of a sheet for one or more column layouts (fingerprints).</summary>
public sealed class SheetVersion
{
    public bool IsGenericReferenceTarget { get; set; }

    // Historical column numbers are evidence, never an instruction to overwrite live fields.
    public List<LegacyRule> LegacyConverters { get; set; } = [];

    /// <summary>Layout fingerprints this version applies to (different clients can share a version).</summary>
    public List<uint> Fingerprints { get; set; } = [];

    /// <summary>Last EXDSchema revision imported for this layout.</summary>
    public string? ExdRevision { get; set; }

    /// <summary>Flat name of the column used when a row is shown as a single value.</summary>
    public string? DefaultColumn { get; set; }

    /// <summary>
    /// Sources the aliases were taken from. A field without an alias for one of these sources has
    /// the same names there as ours.
    /// </summary>
    public List<string> AliasSources { get; set; } = [];

    /// <summary>
    /// What alias sources call columns that none of our fields cover, keyed by source then column.
    /// Keeps upstream names of columns we have not named (or have just unnamed).
    /// </summary>
    public Dictionary<string, SortedDictionary<int, string>> ColumnAliases { get; set; } =
        new(StringComparer.Ordinal);

    /// <summary>
    /// Differences from an alias source a person has looked at and accepted, keyed by source then
    /// column, holding the name that source had then. The mark holds only while the source still
    /// says that name; if it says something new, the difference shows again.
    /// </summary>
    public Dictionary<string, SortedDictionary<int, string>> Reviewed { get; set; } =
        new(StringComparer.Ordinal);

    /// <summary>Provisionally accepted source names to revisit, keyed like Reviewed.</summary>
    public Dictionary<string, SortedDictionary<int, string>> Unknown { get; set; } =
        new(StringComparer.Ordinal);

    /// <summary>Fields in column order. Columns not covered by any field are unnamed.</summary>
    public List<FieldDefinition> Fields { get; set; } = [];

    /// <summary>
    /// Objects the fields belong to (see <see cref="FieldDefinition.Group"/>). They shape the
    /// flat names ("ItemDisposed.Item", "Params[2].Value"), not which columns the fields cover.
    /// </summary>
    public List<GroupDefinition> Groups { get; set; } = [];

    /// <summary>Finds a group by its path ("A/B"); null if there is none.</summary>
    public GroupDefinition? FindGroup(string path)
    {
        GroupDefinition? group = null;
        var list = Groups;
        foreach (var part in path.Split('/'))
        {
            group = list.FirstOrDefault(g => g.Name == part);
            if (group == null)
                return null;
            list = group.Groups;
        }
        return group;
    }

    /// <summary>The groups along a path, outermost first; stops at the first missing one.</summary>
    public List<GroupDefinition> GroupChain(string? path)
    {
        var chain = new List<GroupDefinition>();
        if (path == null)
            return chain;
        var list = Groups;
        foreach (var part in path.Split('/'))
        {
            var group = list.FirstOrDefault(g => g.Name == part);
            if (group == null)
                break;
            chain.Add(group);
            list = group.Groups;
        }
        return chain;
    }

    /// <summary>
    /// Full name of one element of a field: the object path, each array object with the index of
    /// the dimension it binds, then the field name with its remaining indices.
    /// "ItemDisposed.Item", "Params[2].Value", "Cost[1].Items[0]".
    /// </summary>
    public string FlatName(FieldDefinition field, int[] index)
    {
        var sb = new System.Text.StringBuilder();
        var used = new bool[index.Length];
        if (field.Group != null)
        {
            var parts = field.Group.Split('/');
            var chain = GroupChain(field.Group);
            for (var p = 0; p < parts.Length; p++)
            {
                sb.Append(parts[p]);
                if (p < chain.Count && chain[p].IsArray)
                {
                    var d = field.Repeat.FindIndex(r => r.Var == chain[p].Var);
                    if (d >= 0 && !used[d])
                    {
                        used[d] = true;
                        sb.Append('[').Append(index[d]).Append(']');
                    }
                    else
                        sb.Append("[?]");
                }
                sb.Append('.');
            }
        }
        sb.Append(field.Name);
        for (var d = 0; d < index.Length; d++)
            if (!used[d])
                sb.Append('[').Append(index[d]).Append(']');
        return sb.ToString();
    }

    /// <summary>Every element of every field with its column and flat name.</summary>
    public IEnumerable<(
        FieldDefinition Field,
        int[] Index,
        int Column,
        string Name
    )> FlatElements() =>
        Fields.SelectMany(f =>
            f.Elements().Select(e => (f, e.Index, e.Column, FlatName(f, e.Index)))
        );

    /// <summary>
    /// Things a person should check, left by an automatic step such as migration to a new layout.
    /// Cleared once reviewed.
    /// </summary>
    public List<string> Review { get; set; } = [];
}

/// <summary>
/// One name covering one column or a regular grid of columns. Element (i0, i1, ...) is at
/// column <see cref="Column"/> + i0·stride0 + i1·stride1 + ..., and its flat name is
/// Name[i0][i1]... (dimensions in the order listed), behind the path of the object it is in
/// (<see cref="SheetVersion.FlatName"/>).
/// </summary>
public sealed class FieldDefinition
{
    public int Column { get; set; }

    /// <summary>Name; unique among the fields and objects of the same object.</summary>
    public string Name { get; set; } = "";

    /// <summary>Path of the object ("group") this field is a property of ("A/B"); null for the row itself.</summary>
    public string? Group { get; set; }

    /// <summary>Name before automatic grouping, retained even after the review note is cleared.</summary>
    public string? BeforeGrouping { get; set; }

    public List<RepeatDimension> Repeat { get; set; } = [];
    public ConverterInfo Converter { get; set; } = ConverterInfo.None;
    public string? Comment { get; set; }

    /// <summary>V2 reviewer note, independent of export comments.</summary>
    public string? Markup { get; set; }

    /// <summary>Optional EXDSchema comment override. Null inherits the field comment.</summary>
    public string? ExdComment { get; set; }

    /// <summary>
    /// What other definition sources call these columns, keyed by source ("legacy", "exdschema").
    /// A value is either a template with "{0}", "{1}"... for this field's dimensions, or, when no
    /// template fits, one name per element in element order.
    /// </summary>
    public Dictionary<string, AliasNames> Aliases { get; set; } = new(StringComparer.Ordinal);

    public int ElementCount => Repeat.Aggregate(1, (n, r) => n * r.Count);

    /// <summary>Elements in order (last dimension fastest), with their index tuple and column.</summary>
    public IEnumerable<(int[] Index, int Column)> Elements()
    {
        var index = new int[Repeat.Count];
        for (var n = 0; n < ElementCount; n++)
        {
            var rest = n;
            var column = Column;
            for (var d = Repeat.Count - 1; d >= 0; d--)
            {
                index[d] = rest % Repeat[d].Count;
                rest /= Repeat[d].Count;
                column += index[d] * Repeat[d].Stride;
            }
            yield return ((int[])index.Clone(), column);
        }
    }

    /// <summary>Name with indices, without the object path ("Item[2]").</summary>
    public string LocalName(int[] index) => Name + string.Concat(index.Select(i => $"[{i}]"));
}

/// <param name="Count">Number of elements along this dimension.</param>
/// <param name="Stride">Column distance between consecutive elements along this dimension.</param>
/// <param name="Var">Optional index name, used by groups to say which dimension they bind.</param>
public sealed record RepeatDimension(int Count, int Stride, string? Var = null);

/// <summary>Alias of a field in another source: a template or one name per element.</summary>
public sealed class AliasNames
{
    /// <summary>The source has no name for any of the field's columns (written as null).</summary>
    public static readonly AliasNames Unnamed = new();

    public bool IsUnnamed => Template == null && Names == null;

    public string? Template { get; init; }
    public IReadOnlyList<string?>? Names { get; init; }

    public string? NameAt(int element, int[] index) =>
        Template != null
            ? Placeholder.Replace(
                Template,
                m =>
                    index[
                        int.Parse(
                            m.Groups[1].Value,
                            System.Globalization.CultureInfo.InvariantCulture
                        )
                    ]
                        .ToString(System.Globalization.CultureInfo.InvariantCulture)
            )
        : Names != null && element < Names.Count ? Names[element]
        : null;

    // Only "{digits}" is a placeholder, so legacy names such as "Item{Receive}" stay literal.
    private static readonly System.Text.RegularExpressions.Regex Placeholder = new(@"\{(\d+)\}");
}

/// <summary>
/// An object made of the fields (and objects) inside it. Without <see cref="Count"/> it is a
/// single object ("ItemDisposed.Item"). With a count it is an array of objects: element i is made
/// of element i, along the dimension named <see cref="Var"/>, of everything inside it
/// ("Params[i].Value"). How the members are spread over the row (one object after another, or
/// one member array after another) is up to each field's columns and strides.
/// </summary>
public sealed class GroupDefinition
{
    public string Name { get; set; } = "";
    public int? Count { get; set; }
    public string? Var { get; set; }
    public List<GroupDefinition> Groups { get; set; } = [];
    public string? Comment { get; set; }

    /// <summary>V2 reviewer note, independent of export comments.</summary>
    public string? Markup { get; set; }

    public bool IsArray => Count != null;
}

public sealed record LegacyRule(int Column, string? Name, ConverterInfo Converter);
