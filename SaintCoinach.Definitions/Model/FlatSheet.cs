namespace SaintCoinach.Schema.Model;

public enum ConverterKind
{
    None,

    /// <summary>Link to one or more sheets by primary key (multiple targets: first sheet that has the key).</summary>
    Link,

    /// <summary>Link whose target depends on the value of another column.</summary>
    Conditional,
    Icon,
    Color,
    ModelId,

    /// <summary>SC "generic": key ranges decide the target sheet.</summary>
    Generic,

    /// <summary>SC "tomestone": tomestone index or item id.</summary>
    Tomestone,
    Quad,
    Byte4,
}

/// <summary>One case of a conditional link: when the switch column equals <see cref="Value"/>.</summary>
public sealed record ConditionalCase(
    int Value,
    IReadOnlyList<string> Targets,
    string? KeyColumn = null,
    string? ProjectColumn = null
);

public sealed record ConverterInfo
{
    public ConverterKind Kind { get; init; }
    public IReadOnlyList<string> Targets { get; init; } = [];
    public string? SwitchColumn { get; init; }
    public IReadOnlyList<ConditionalCase> Cases { get; init; } = [];

    public static readonly ConverterInfo None = new() { Kind = ConverterKind.None };

    /// <summary>Compact, order-independent text form used in reports and comparisons.</summary>
    public override string ToString() =>
        Kind switch
        {
            ConverterKind.None => "",
            ConverterKind.Link => $"link({string.Join('/', Targets)})",
            ConverterKind.Conditional => $"cond({SwitchColumn}:"
                + string.Join(
                    ';',
                    Cases.Select(c =>
                        $"{c.Value}={string.Join('/', c.Targets)}"
                        + (c.KeyColumn != null ? $",key={c.KeyColumn}" : "")
                        + (c.ProjectColumn != null ? $",project={c.ProjectColumn}" : "")
                    )
                )
                + ")",
            _ => Kind.ToString().ToLowerInvariant(),
        };

    /// <summary>All sheets this converter can point to (null if it is not a link).</summary>
    public IReadOnlySet<string>? AllTargets =>
        Kind switch
        {
            ConverterKind.Link => Targets.ToHashSet(),
            ConverterKind.Conditional => Cases.SelectMany(c => c.Targets).ToHashSet(),
            _ => null,
        };
}

/// <summary>Name and converter of one EXH column, from some definition source.</summary>
public sealed record FlatField(int Column, string? Name, ConverterInfo Converter)
{
    public string? Comment { get; init; }
}

/// <summary>
/// A sheet definition reduced to one entry per EXH column, independent of how the source format
/// groups or nests fields. Everything that compares or converts definitions works on this.
/// </summary>
public sealed class FlatSheet
{
    public required string Sheet { get; init; }
    public required string Source { get; init; }
    public bool IsGenericReferenceTarget { get; init; }
    public string? DefaultColumn { get; init; }

    /// <summary>Column count the source describes (may differ from the client's if the source is stale).</summary>
    public required int DefinedColumnCount { get; init; }

    /// <summary>Fields keyed by EXH column index. Columns the source does not name are absent.</summary>
    public required IReadOnlyDictionary<int, FlatField> Fields { get; init; }

    /// <summary>Problems found while flattening (count mismatch, unknown converter...).</summary>
    public IReadOnlyList<string> Warnings { get; init; } = [];

    public FlatField? this[int column] => Fields.TryGetValue(column, out var f) ? f : null;
}
