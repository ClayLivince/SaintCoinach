using SaintCoinach.Schema.Formats.V2;
using SaintCoinach.Schema.Layout;
using SaintCoinach.Schema.Model;

namespace SaintCoinach.Definitions;

public static class ReleaseValidation
{
    public static int Validate(string folder)
    {
        var definitions = new Dictionary<string, SheetDefinition>();
        foreach (var file in Directory.EnumerateFiles(folder, "*.json"))
        {
            try
            {
                var sheet = DefinitionJson.ReadFile(file);
                if (
                    sheet.Sheet != Path.GetFileNameWithoutExtension(file)
                    || sheet.Versions.Count == 0
                )
                    throw new InvalidDataException("Sheet name or versions invalid");
                definitions.Add(sheet.Sheet, sheet);
            }
            catch (Exception ex)
                when (ex is not (OutOfMemoryException or OperationCanceledException))
            {
                throw new InvalidDataException(
                    "Invalid definition: " + Path.GetFileName(file) + " " + ex.Message,
                    ex
                );
            }
        }
        if (!definitions.ContainsKey("Item"))
            throw new InvalidDataException("Missing Item");
        var snapshots = Directory
            .EnumerateFiles(Path.Combine(folder, "layouts"), "*.json")
            .Select(file =>
            {
                var layout = LayoutSnapshot.Read(file);
                if (Path.GetFileName(file) != LayoutSnapshot.FileName(layout))
                    throw new InvalidDataException("Layout mismatch: " + file);
                return layout;
            })
            .ToDictionary(x => (x.Name, x.Fingerprint));
        foreach (var (name, sheet) in definitions)
        {
            var seen = new HashSet<uint>();
            foreach (var version in sheet.Versions)
            {
                if (version.Fingerprints.Count == 0)
                    throw new InvalidDataException("Missing fingerprint: " + name);
                foreach (var fp in version.Fingerprints)
                {
                    if (!seen.Add(fp) || !snapshots.TryGetValue((name, fp), out var layout))
                        throw new InvalidDataException($"Missing or duplicate layout: {name}.{fp}");
                    var issues = DefinitionResolver.ValidateDetailed(name, version, layout);
                    if (issues.Count != 0)
                        throw new InvalidDataException(name + ": " + issues[0].Message);
                }
            }
        }
        var rules = XivRules.Load(folder);
        if (!string.IsNullOrWhiteSpace(rules.Warning))
            throw new InvalidDataException(rules.Warning);
        return definitions.Count;
    }
}
