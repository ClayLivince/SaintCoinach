using System.Collections.Frozen;
using System.Globalization;
using System.Text.Json;

namespace SaintCoinach.Definitions;

/// <summary>Immutable lookup data supplied separately from the sheet layouts.</summary>
public sealed class XivRules
{
    public const string RelativePath = "config/xiv.json";
    public string Source { get; }
    public string? Warning { get; private set; }
    private readonly Dictionary<string, string> sources = new(StringComparer.Ordinal);

    public string? SourceFor(string map) => sources.GetValueOrDefault(map);

    private readonly Dictionary<string, FrozenDictionary<string, string>> maps = new(
        StringComparer.Ordinal
    );

    private XivRules(string source, string? warning = null) =>
        (Source, Warning) = (source, warning);

    public string? Lookup(string map, string key) =>
        maps.GetValueOrDefault(map)?.GetValueOrDefault(key);

    public string? Lookup(string map, int key) =>
        Lookup(map, key.ToString(CultureInfo.InvariantCulture));

    public int? Id(string map, string key) =>
        int.TryParse(Lookup(map, key), NumberStyles.None, CultureInfo.InvariantCulture, out var id)
            ? id
            : null;

    public int? Id(string map, int key) => Id(map, key.ToString(CultureInfo.InvariantCulture));

    public static XivRules Parse(string json, string source)
    {
        using var doc = JsonDocument.Parse(
            json,
            new JsonDocumentOptions { AllowDuplicateProperties = false }
        );
        if (!doc.RootElement.TryGetProperty("version", out var version) || version.GetInt32() != 1)
            throw new InvalidDataException("Unsupported XIV mapping version.");
        var rules = new XivRules(source);
        foreach (var group in doc.RootElement.EnumerateObject())
        {
            if (group.Name == "version")
                continue;
            var map = new Dictionary<string, string>();
            foreach (var pair in group.Value.EnumerateObject())
            {
                var value = pair.Value;
                if (
                    value.ValueKind == JsonValueKind.Number
                    && value.TryGetInt32(out var id)
                    && id >= 0
                )
                    map.Add(pair.Name, id.ToString(CultureInfo.InvariantCulture));
                else if (
                    value.ValueKind == JsonValueKind.String
                    && !string.IsNullOrWhiteSpace(value.GetString())
                )
                    map.Add(pair.Name, value.GetString()!);
                else
                    throw new InvalidDataException($"Invalid mapping {group.Name}.{pair.Name}.");
            }
            rules.sources.Add(group.Name, source);
            rules.maps.Add(group.Name, map.ToFrozenDictionary(StringComparer.Ordinal));
        }
        return rules;
    }

    internal static XivRules ReadSet(
        string json,
        string source,
        Func<string, (string Json, string Source)> read,
        bool tolerateErrors = false
    )
    {
        using var doc = JsonDocument.Parse(
            json,
            new JsonDocumentOptions { AllowDuplicateProperties = false }
        );
        if (!doc.RootElement.TryGetProperty("version", out var version) || version.GetInt32() == 1)
            return Parse(json, source);
        if (
            version.GetInt32() != 2
            || !doc.RootElement.TryGetProperty("files", out var files)
            || files.GetArrayLength() == 0
        )
            throw new InvalidDataException("Invalid XIV mapping manifest.");
        var result = new XivRules(source);
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "xiv.json" };
        var warnings = new List<string>();
        foreach (var entry in files.EnumerateArray())
        {
            var name = entry.GetString();
            if (
                name == null
                || !System.Text.RegularExpressions.Regex.IsMatch(name, @"^[A-Za-z0-9_-]+[.]json\z")
                || !seen.Add(name)
            )
                throw new InvalidDataException($"Invalid or duplicate mapping filename: {name}");
            try
            {
                var part = read(name);
                var rules = Parse(part.Json, part.Source);
                foreach (var key in rules.maps.Keys)
                    if (result.maps.ContainsKey(key))
                        throw new InvalidDataException($"Duplicate mapping {key} in {name}.");
                foreach (var pair in rules.maps)
                {
                    result.maps.Add(pair.Key, pair.Value);
                    result.sources.Add(pair.Key, part.Source);
                }
            }
            catch (Exception e) when (tolerateErrors && IsMappingError(e))
            {
                warnings.Add($"{name}: {e.Message}");
            }
        }
        if (warnings.Count != 0)
            result.Warning = string.Join(Environment.NewLine, warnings);
        return result;
    }

    private static bool IsMappingError(Exception e) =>
        e
            is IOException
                or InvalidDataException
                or JsonException
                or InvalidOperationException
                or FormatException
                or UnauthorizedAccessException
                or ArgumentException;

    public static XivRules Load(string directory)
    {
        var path = Path.Combine(directory, RelativePath);
        try
        {
            return ReadSet(
                File.ReadAllText(path),
                path,
                name =>
                {
                    var file = Path.Combine(directory, "config", name);
                    return (File.ReadAllText(file), file);
                },
                tolerateErrors: true
            );
        }
        catch (Exception e) when (IsMappingError(e))
        {
            return new(path, $"XIV mappings unavailable: {e.Message}");
        }
    }

    internal static XivRules Missing(string source) =>
        new(source, $"No {RelativePath} in {source}.");
}
