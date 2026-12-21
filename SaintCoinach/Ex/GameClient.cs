#nullable enable
namespace SaintCoinach.Ex;

/// <summary>Distribution hint only. Multiple installations can have the same edition and build.</summary>
public enum ClientEdition
{
    Unknown,
    Global,
    China,
    Korea,
    Taiwan,
    Benchmark,
}

public sealed record GameClient(string Path, params Language[] Languages)
{
    /// <summary>Override automatic classification for custom or incomplete installations.</summary>
    public ClientEdition? Edition { get; init; }

    /// <summary>Optional standalone V2 definitions for this installation, selected before realm defaults.</summary>
    public string? DefinitionDirectory { get; init; }

    /// <summary>Allow a partial, type-preserving mapping when the exact EXH version is absent. Set false for strict reads.</summary>
    public bool AllowInferredColumns { get; init; } = true;
    public bool AllowPartialSheets { get; init; }
}
