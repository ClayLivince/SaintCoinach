#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using SaintCoinach.Schema.Formats.V2;
using SaintCoinach.Schema.Layout;
using SaintCoinach.Schema.Model;

namespace SaintCoinach.Ex;

internal static class DefinitionBundle
{
    internal static (Dictionary<string, SheetDefinition>, Func<string, SheetLayout?>) ReadDirectory(
        string root,
        Action<string>? warning
    )
    {
        var definitions = DefinitionJson.ReadDirectory(root, warning);
        return (
            definitions,
            name =>
            {
                var path = Path.Combine(root, "layouts", name);
                return File.Exists(path) ? LayoutSnapshot.Read(path) : null;
            }
        );
    }

    public static (Dictionary<string, SheetDefinition>, Func<string, SheetLayout?>) Load()
    {
        using var stream =
            typeof(DefinitionBundle).Assembly.GetManifestResourceStream("SaintCoinach.Sheets.zip")
            ?? throw new InvalidDataException("Missing bundled V2 definitions.");
        using var archive = new ZipArchive(stream);
        var definitions = new Dictionary<string, SheetDefinition>(StringComparer.Ordinal);
        var layouts = new Dictionary<string, Lazy<SheetLayout>>(StringComparer.Ordinal);
        foreach (var entry in archive.Entries)
        {
            using var reader = new StreamReader(entry.Open());
            var json = reader.ReadToEnd();
            if (entry.FullName.StartsWith("layouts/", StringComparison.Ordinal))
                layouts.Add(entry.Name, new Lazy<SheetLayout>(() => LayoutSnapshot.Parse(json)));
            else
            {
                var definition = DefinitionJson.Parse(json);
                definitions.Add(definition.Sheet, definition);
            }
        }
        return (definitions, file => layouts.GetValueOrDefault(file)?.Value);
    }
}
