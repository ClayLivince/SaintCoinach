using SaintCoinach.Schema.Layout;
using SaintCoinach.Schema.Model;

namespace SaintCoinach.Definitions;

public enum LayoutStatus
{
    Compatible,
    MissingDefinition,
    MissingVersion,
    Changed,
    Invalid,
    Absent,
}

public sealed record DefinitionCheck(
    string Sheet,
    LayoutStatus Status,
    uint? Fingerprint,
    LayoutComparison? Difference,
    IReadOnlyList<DefinitionIssue> Issues
)
{
    public string? ReleaseCommit { get; init; }
    public string? ReleaseBranch { get; init; }
    public bool Compatible => Status == LayoutStatus.Compatible;

    public static DefinitionCheck Inspect(
        string directory,
        SheetLayout layout,
        SheetDefinition? definition
    ) => Evaluate(layout, definition, LayoutComparison.Check(directory, layout, definition));

    public static DefinitionCheck Evaluate(
        SheetLayout layout,
        SheetDefinition? definition,
        LayoutComparison? difference
    )
    {
        var version = definition?.FindVersion(layout.Fingerprint);
        IReadOnlyList<DefinitionIssue> issues =
            version == null
                ? []
                : DefinitionResolver.ValidateDetailed(layout.Name, version, layout);
        var status =
            definition == null ? LayoutStatus.MissingDefinition
            : version == null ? LayoutStatus.MissingVersion
            : difference != null ? LayoutStatus.Changed
            : issues.Count != 0 ? LayoutStatus.Invalid
            : LayoutStatus.Compatible;
        return new(layout.Name, status, layout.Fingerprint, difference, issues);
    }

    public static DefinitionCheck Absent(string name) =>
        new(name, LayoutStatus.Absent, null, null, []);
}
