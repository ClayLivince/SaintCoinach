using SaintCoinach.Schema.Model;

namespace SaintCoinach.Schema.Layout;

public sealed record LayoutComparison(string Summary, IReadOnlyList<string> Details)
{
    public static LayoutComparison? Check(
        string directory,
        SheetLayout current,
        SheetDefinition? definition
    ) =>
        Check(
            current,
            definition,
            file =>
            {
                var path = Path.Combine(directory, "layouts", file);
                return File.Exists(path) ? LayoutSnapshot.Read(path) : null;
            }
        );

    public static LayoutComparison? Check(
        SheetLayout current,
        SheetDefinition? definition,
        Func<string, SheetLayout?> snapshot
    )
    {
        if (definition == null)
            return new("New sheet (no definition)", []);
        var matched = definition.FindVersion(current.Fingerprint) != null;
        // When no version matches, label the reference explicitly. Version order need not be chronological.
        var ids = matched
            ? [current.Fingerprint]
            : definition.Versions.SelectMany(v => v.Fingerprints).Reverse().Distinct().ToArray();
        foreach (var id in ids)
        {
            var path = $"{LayoutSnapshot.SheetFileStem(current.Name)}.{id}.json";
            try
            {
                var old = snapshot(path);
                if (old == null)
                    continue;
                if (old.Name != current.Name || old.Fingerprint != id)
                    return new($"Invalid baseline {Path.GetFileName(path)}", []);
                return Compare(old, current);
            }
            catch (Exception ex)
                when (ex
                        is IOException
                            or UnauthorizedAccessException
                            or System.Text.Json.JsonException
                            or InvalidOperationException
                            or ArgumentException
                            or FormatException
                            or OverflowException
                            or InvalidDataException
                )
            {
                return new($"Cannot verify {Path.GetFileName(path)}: {ex.Message}", []);
            }
        }
        return matched
            ? null
            : new($"Unrecognized EXH {current.Fingerprint}, no baseline snapshot", []);
    }

    public static LayoutComparison? Compare(SheetLayout old, SheetLayout current)
    {
        var changes = new List<string>();
        if (old.IsSubrow != current.IsSubrow)
            changes.Add($"variant {(old.IsSubrow ? 2 : 1)} -> {(current.IsSubrow ? 2 : 1)}");
        if (old.FixedRowSize is ushort a && current.FixedRowSize is ushort b && a != b)
            changes.Add($"fixed row size {a} -> {b}");
        var before = old.Columns;
        var after = current.Columns;
        if (before.Count != after.Count)
            changes.Add($"columns {before.Count} -> {after.Count}");
        // Compare declared slots. A moved offset alone does not establish field identity.
        var details = new List<string>();
        for (int i = 0; i < Math.Max(before.Count, after.Count); i++)
        {
            if (i < before.Count && i < after.Count && before[i] == after[i])
                continue;
            string left = i < before.Count ? $"{before[i].Type}@{before[i].Offset}" : "-";
            string right = i < after.Count ? $"{after[i].Type}@{after[i].Offset}" : "-";
            details.Add($"#{i} {left} -> {right}");
        }
        if (details.Count > 0)
            changes.Add($"{details.Count} changed slots");
        if (changes.Count == 0)
            return null;
        return new(
            $"EXH {old.Fingerprint} -> {current.Fingerprint}, " + string.Join(", ", changes),
            details
        );
    }
}
