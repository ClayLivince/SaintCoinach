using System.Globalization;
using System.Text;
using System.Text.Json.Nodes;
using SaintCoinach.Schema.GameData;

namespace SaintCoinach.Schema.Layout;

/// <summary>
/// Saved column layout of one sheet for one fingerprint ("layouts/&lt;Sheet&gt;.&lt;fingerprint&gt;.json").
/// Definitions refer to layouts only by fingerprint; the snapshot keeps offsets and types so
/// versions can be checked and migrated without the client that produced them.
/// </summary>
public static class LayoutSnapshot
{
    // A logical EXL name may include a subdirectory. Keep all definitions and snapshots flat.
    public static string SheetFileStem(string name) =>
        name.IndexOfAny(Path.GetInvalidFileNameChars()) < 0
        && !name.Contains('/')
        && !name.Contains('\\')
        && !name.Contains('%')
            ? name
            : Uri.EscapeDataString(name);

    public static string FileName(SheetLayout layout) =>
        $"{SheetFileStem(layout.Name)}.{layout.Fingerprint.ToString(CultureInfo.InvariantCulture)}.json";

    public static void Write(string directory, SheetLayout layout)
    {
        Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, FileName(layout));
        if (File.Exists(path))
            return; // Preserve the reviewed baseline.
        var sb = new StringBuilder();
        sb.Append("{\n");
        sb.Append($"  \"sheet\": \"{layout.Name}\",\n");
        sb.Append($"  \"fingerprint\": {layout.Fingerprint},\n");
        sb.Append($"  \"variant\": {(layout.IsSubrow ? 2 : 1)},\n");
        if (layout.FixedRowSize is ushort size)
            sb.Append($"  \"fixedRowSize\": {size},\n");
        sb.Append("  \"columns\": [\n");
        for (var i = 0; i < layout.Columns.Count; i++)
        {
            var c = layout.Columns[i];
            sb.Append(
                $"    {{\"index\":{c.Index},\"type\":\"{c.Type.ToName()}\",\"offset\":{c.Offset}}}"
            );
            sb.Append(i < layout.Columns.Count - 1 ? ",\n" : "\n");
        }
        sb.Append("  ]\n}\n");
        File.WriteAllText(path, sb.ToString(), new UTF8Encoding(false));
    }

    public static SheetLayout Read(string path) => Parse(File.ReadAllText(path));

    public static SheetLayout Parse(string json)
    {
        var root =
            JsonNode.Parse(json) as JsonObject ?? throw new InvalidDataException("Invalid layout.");
        if (
            root["sheet"] == null
            || root["variant"]?.GetValue<int>() is not (1 or 2)
            || root["columns"] is not JsonArray entries
        )
            throw new InvalidDataException("Invalid snapshot header.");
        for (int i = 0; i < entries.Count; i++)
            if (
                entries[i] is not JsonObject item
                || item["index"]?.GetValue<int>() != i
                || item["type"] == null
                || item["offset"] == null
            )
                throw new InvalidDataException($"Invalid snapshot column #{i}.");
        var columns = root["columns"]!
            .AsArray()
            .Select(c => new ExcelColumn(
                (int)c!["index"]!,
                ColumnTypeNames.Parse((string)c["type"]!),
                checked((ushort)(int)c["offset"]!)
            ))
            .ToArray();
        return new SheetLayout((string)root["sheet"]!, (int)root["variant"]! == 2, columns)
        {
            FixedRowSize = root["fixedRowSize"]?.GetValue<ushort>(),
        };
    }
}
