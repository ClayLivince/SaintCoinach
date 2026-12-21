using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using SaintCoinach.Schema.Model;

namespace SaintCoinach.Schema.Formats.V2;

/// <summary>
/// Reads and writes v2 definition files. The layout of the written text is fixed (one field or
/// group per line, keys in a fixed order) so that git diffs stay small and readable.
/// </summary>
public static class DefinitionJson
{
    public const string Extension = ".json";

    private static readonly JsonSerializerOptions Compact = new()
    {
        WriteIndented = false,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    private static readonly JsonDocumentOptions ReadOptions = new()
    {
        AllowTrailingCommas = true,
        CommentHandling = JsonCommentHandling.Skip,
    };

    // ---------- reading ----------

    public static Dictionary<string, SheetDefinition> ReadDirectory(
        string directory,
        Action<string>? warning = null
    )
    {
        var result = new Dictionary<string, SheetDefinition>(StringComparer.Ordinal);
        foreach (var file in Directory.EnumerateFiles(directory, "*" + Extension))
        {
            try
            {
                var def = ReadFile(file);
                if (!result.TryAdd(def.Sheet, def))
                    throw new InvalidDataException(
                        $"Duplicate definition for {def.Sheet} in {file}."
                    );
            }
            catch (Exception e)
                when (warning != null
                    && e is not (OutOfMemoryException or OperationCanceledException)
                )
            {
                warning($"{Path.GetFileName(file)}: {e.Message}");
            }
        }
        return result;
    }

    public static SheetDefinition ReadFile(string path) => Parse(File.ReadAllText(path));

    public static SheetDefinition Parse(string json)
    {
        var root = JsonNode.Parse(json, documentOptions: ReadOptions)!.AsObject();
        return new SheetDefinition
        {
            Sheet = (string)root["sheet"]!,
            Versions = root["versions"]!.AsArray().Select(v => ReadVersion(v!.AsObject())).ToList(),
        };
    }

    private static SheetVersion ReadVersion(JsonObject o)
    {
        var version = new SheetVersion
        {
            Fingerprints = o["fingerprints"]?.AsArray().Select(f => (uint)f!).ToList() ?? [],
            ExdRevision = (string?)o["exdRevision"],
            DefaultColumn = (string?)o["defaultColumn"],
            IsGenericReferenceTarget = (bool?)o["isGenericReferenceTarget"] ?? false,
            LegacyConverters =
                o["legacyConverters"]
                    ?.AsArray()
                    .Select(n => new LegacyRule(
                        (int)n!["column"]!,
                        (string?)n["name"],
                        ReadConverter(n["converter"]!.AsObject())
                    ))
                    .ToList()
                ?? [],
            AliasSources = o["aliasSources"]?.AsArray().Select(s => (string)s!).ToList() ?? [],
            ColumnAliases = ReadByColumn(o["columnAliases"]),
            Reviewed = ReadByColumn(o["reviewed"]),
            Unknown = ReadByColumn(o["unknown"]),
            Fields = o["fields"]?.AsArray().Select(f => ReadField(f!.AsObject())).ToList() ?? [],
            Groups = o["groups"]?.AsArray().Select(g => ReadGroup(g!.AsObject())).ToList() ?? [],
            Review = o["review"]?.AsArray().Select(s => (string)s!).ToList() ?? [],
        };
        // Early files listed the members in each group (all groups were arrays then).
        if (o["groups"] is JsonArray groups && groups.OfType<JsonObject>().Any(HasOldMembers))
        {
            // names were the field's own name then: find what they point at before adding the path
            (FieldDefinition, int[])? Locate(string? name) =>
                name == null
                    ? null
                    : version
                        .Fields.SelectMany(f => f.Elements().Select(e => (f, e.Index)))
                        .Where(x => x.f.LocalName(x.Index) == name)
                        .Select(x => ((FieldDefinition, int[])?)x)
                        .FirstOrDefault();
            var defaultAt = Locate(version.DefaultColumn);
            var switches = version
                .Fields.Where(f => f.Converter.SwitchColumn != null)
                .ToDictionary(f => f, f => Locate(f.Converter.SwitchColumn));
            ReadOldMembers(version, groups, null);
            if (defaultAt is { } d)
                version.DefaultColumn = version.FlatName(d.Item1, d.Item2);
            foreach (var (f, at) in switches)
                if (at is { } sw)
                    f.Converter = f.Converter with
                    {
                        SwitchColumn = version.FlatName(sw.Item1, sw.Item2),
                    };
        }
        return version;
    }

    private static bool HasOldMembers(JsonObject g) =>
        g["fields"] != null
        || (g["groups"] is JsonArray sub && sub.OfType<JsonObject>().Any(HasOldMembers));

    private static void ReadOldMembers(SheetVersion version, JsonArray groups, string? parent)
    {
        foreach (var g in groups.OfType<JsonObject>())
        {
            var path = parent == null ? (string)g["name"]! : $"{parent}/{(string)g["name"]!}";
            foreach (var name in g["fields"]?.AsArray().Select(f => (string)f!) ?? [])
                if (
                    version.Fields.FirstOrDefault(f => f.Name == name && f.Group == null) is
                    { } field
                )
                    field.Group = path;
            if (g["groups"] is JsonArray sub)
                ReadOldMembers(version, sub, path);
        }
    }

    private static FieldDefinition ReadField(JsonObject o)
    {
        var field = new FieldDefinition
        {
            Column = (int)o["column"]!,
            Name = (string)o["name"]!,
            Group = (string?)o["group"],
            BeforeGrouping = (string?)o["beforeGrouping"],
            Repeat =
                o["repeat"]
                    ?.AsArray()
                    .Select(r => new RepeatDimension(
                        (int)r!["count"]!,
                        (int?)r["stride"] ?? 1,
                        (string?)r["var"]
                    ))
                    .ToList()
                ?? [],
            Converter = o["converter"] is JsonObject c ? ReadConverter(c) : ConverterInfo.None,
            Markup = (string?)o["markup"],
            Comment = (string?)o["comment"],
            ExdComment = (string?)o["exdComment"],
        };
        if (o["aliases"] is JsonObject aliases)
            foreach (var (source, value) in aliases)
                field.Aliases[source] = value switch
                {
                    null => AliasNames.Unnamed,
                    JsonArray names => new AliasNames
                    {
                        Names = names.Select(n => (string?)n).ToArray(),
                    },
                    _ => new AliasNames { Template = (string?)value },
                };
        return field;
    }

    private static GroupDefinition ReadGroup(JsonObject o) =>
        new()
        {
            Name = (string)o["name"]!,
            Count = (int?)o["count"],
            Var = o["count"] == null ? null : (string?)o["var"] ?? "i",
            Groups = o["groups"]?.AsArray().Select(g => ReadGroup(g!.AsObject())).ToList() ?? [],
            Markup = (string?)o["markup"],
            Comment = (string?)o["comment"],
        };

    private static ConverterInfo ReadConverter(JsonObject o)
    {
        var type = (string)o["type"]!;
        return type switch
        {
            "link" => new ConverterInfo
            {
                Kind = ConverterKind.Link,
                Targets = Strings(o["targets"]),
            },
            "cond" => new ConverterInfo
            {
                Kind = ConverterKind.Conditional,
                SwitchColumn = (string?)o["switch"],
                Cases = o["cases"]!
                    .AsArray()
                    .Select(c => new ConditionalCase(
                        (int)c!["value"]!,
                        Strings(c["targets"]),
                        (string?)c["key"],
                        (string?)c["project"]
                    ))
                    .ToArray(),
            },
            "icon" => new ConverterInfo { Kind = ConverterKind.Icon },
            "quad" => new ConverterInfo { Kind = ConverterKind.Quad },
            "byte4" => new ConverterInfo { Kind = ConverterKind.Byte4 },
            "color" => new ConverterInfo { Kind = ConverterKind.Color },
            "modelId" => new ConverterInfo { Kind = ConverterKind.ModelId },
            "generic" => new ConverterInfo { Kind = ConverterKind.Generic },
            "tomestone" => new ConverterInfo { Kind = ConverterKind.Tomestone },
            _ => throw new InvalidDataException($"Unknown converter type '{type}'."),
        };
    }

    private static string[] Strings(JsonNode? node) =>
        node?.AsArray().Select(t => (string)t!).ToArray() ?? [];

    // ---------- writing ----------

    public static void WriteFile(string path, SheetDefinition definition)
    {
        using var writer = new StreamWriter(path, false, new UTF8Encoding(false))
        {
            NewLine = "\n",
        };
        Write(writer, definition);
    }

    public static string ToJson(SheetDefinition definition)
    {
        using var sw = new StringWriter { NewLine = "\n" };
        Write(sw, definition);
        return sw.ToString();
    }

    public static void Write(TextWriter w, SheetDefinition definition)
    {
        w.WriteLine("{");
        w.WriteLine($"  \"sheet\": {Str(definition.Sheet)},");
        w.WriteLine("  \"versions\": [");
        for (var v = 0; v < definition.Versions.Count; v++)
        {
            var version = definition.Versions[v];
            w.WriteLine("    {");
            w.WriteLine($"      \"fingerprints\": [{string.Join(", ", version.Fingerprints)}],");
            if (version.ExdRevision != null)
                w.WriteLine($"      \"exdRevision\": {Str(version.ExdRevision)},");
            if (version.DefaultColumn != null)
                w.WriteLine($"      \"defaultColumn\": {Str(version.DefaultColumn)},");
            if (version.IsGenericReferenceTarget)
                w.WriteLine("      \"isGenericReferenceTarget\": true,");
            if (version.LegacyConverters.Count != 0)
                WriteList(
                    w,
                    "legacyConverters",
                    version
                        .LegacyConverters.Select(r => new JsonObject
                        {
                            ["column"] = r.Column,
                            ["name"] = r.Name,
                            ["converter"] = ConverterNode(r.Converter),
                        })
                        .ToList(),
                    true
                );
            if (version.AliasSources.Count > 0)
                w.WriteLine(
                    $"      \"aliasSources\": [{string.Join(", ", version.AliasSources.Select(Str))}],"
                );
            if (version.Review.Count > 0)
            {
                // one note per line
                w.WriteLine("      \"review\": [");
                w.WriteLine(string.Join(",\n", version.Review.Select(r => "        " + Str(r))));
                w.WriteLine("      ],");
            }
            WriteByColumn(w, "columnAliases", version.ColumnAliases);
            WriteByColumn(w, "reviewed", version.Reviewed);
            WriteByColumn(w, "unknown", version.Unknown);
            WriteList(
                w,
                "fields",
                version.Fields.Select(FieldNode).ToList(),
                version.Groups.Count > 0
            );
            if (version.Groups.Count > 0)
                WriteList(w, "groups", version.Groups.Select(GroupNode).ToList(), false);
            w.WriteLine(v < definition.Versions.Count - 1 ? "    }," : "    }");
        }
        w.WriteLine("  ]");
        w.WriteLine("}");
    }

    private static void WriteList(TextWriter w, string key, List<JsonObject> items, bool more)
    {
        if (items.Count == 0)
        {
            w.WriteLine($"      \"{key}\": []{(more ? "," : "")}");
            return;
        }
        w.WriteLine($"      \"{key}\": [");
        for (var i = 0; i < items.Count; i++)
            w.WriteLine(
                "        " + items[i].ToJsonString(Compact) + (i < items.Count - 1 ? "," : "")
            );
        w.WriteLine(more ? "      ]," : "      ]");
    }

    private static Dictionary<string, SortedDictionary<int, string>> ReadByColumn(JsonNode? node) =>
        node is JsonObject o
            ? o.ToDictionary(
                p => p.Key,
                p => new SortedDictionary<int, string>(
                    p.Value!.AsObject()
                        .ToDictionary(
                            c =>
                                int.Parse(c.Key, System.Globalization.CultureInfo.InvariantCulture),
                            c => (string)c.Value!
                        )
                ),
                StringComparer.Ordinal
            )
            : new Dictionary<string, SortedDictionary<int, string>>(StringComparer.Ordinal);

    /// <summary>One line per source: {"12":"Name","13":"Other"}.</summary>
    private static void WriteByColumn(
        TextWriter w,
        string key,
        Dictionary<string, SortedDictionary<int, string>> bySource
    )
    {
        var parts = bySource
            .Where(p => p.Value.Count > 0)
            .OrderBy(p => p.Key, StringComparer.Ordinal)
            .Select(p =>
            {
                var o = new JsonObject();
                foreach (var (c, n) in p.Value)
                    o[c.ToString(System.Globalization.CultureInfo.InvariantCulture)] = n;
                return $"        {Str(p.Key)}: {o.ToJsonString(Compact)}";
            })
            .ToList();
        if (parts.Count == 0)
            return;
        w.WriteLine($"      {Str(key)}: {{");
        w.WriteLine(string.Join(",\n", parts));
        w.WriteLine("      },");
    }

    private static string Str(string s) => JsonValue.Create(s).ToJsonString(Compact);

    private static JsonObject FieldNode(FieldDefinition f)
    {
        var o = new JsonObject { ["column"] = f.Column, ["name"] = f.Name };
        if (f.Group != null)
            o["group"] = f.Group;
        if (f.BeforeGrouping != null)
            o["beforeGrouping"] = f.BeforeGrouping;
        if (f.Repeat.Count > 0)
            o["repeat"] = new JsonArray(
                f.Repeat.Select(r =>
                    {
                        var d = new JsonObject { ["count"] = r.Count, ["stride"] = r.Stride };
                        if (r.Var != null)
                            d["var"] = r.Var;
                        return (JsonNode)d;
                    })
                    .ToArray()
            );
        if (f.Converter.Kind != ConverterKind.None)
            o["converter"] = ConverterNode(f.Converter);
        if (f.Markup != null)
            o["markup"] = f.Markup;
        if (f.Comment != null)
            o["comment"] = f.Comment;
        if (f.ExdComment != null)
            o["exdComment"] = f.ExdComment;
        if (f.Aliases.Count > 0)
        {
            var a = new JsonObject();
            foreach (var (source, alias) in f.Aliases.OrderBy(p => p.Key, StringComparer.Ordinal))
                a[source] =
                    alias.Template != null ? JsonValue.Create(alias.Template)
                    : alias.Names != null
                        ? new JsonArray(
                            alias.Names.Select(n => (JsonNode?)JsonValue.Create(n)).ToArray()
                        )
                    : null;
            o["aliases"] = a;
        }
        return o;
    }

    private static JsonObject GroupNode(GroupDefinition g)
    {
        var o = new JsonObject { ["name"] = g.Name };
        if (g.IsArray)
        {
            o["count"] = g.Count;
            o["var"] = g.Var;
        }
        if (g.Groups.Count > 0)
            o["groups"] = new JsonArray(g.Groups.Select(s => (JsonNode)GroupNode(s)).ToArray());
        if (g.Markup != null)
            o["markup"] = g.Markup;
        if (g.Comment != null)
            o["comment"] = g.Comment;
        return o;
    }

    private static JsonObject ConverterNode(ConverterInfo c) =>
        c.Kind switch
        {
            ConverterKind.Link => new JsonObject
            {
                ["type"] = "link",
                ["targets"] = StringArray(c.Targets),
            },
            ConverterKind.Conditional => new JsonObject
            {
                ["type"] = "cond",
                ["switch"] = c.SwitchColumn,
                ["cases"] = new JsonArray(
                    c.Cases.Select(x =>
                        {
                            var o = new JsonObject
                            {
                                ["value"] = x.Value,
                                ["targets"] = StringArray(x.Targets),
                            };
                            if (x.KeyColumn != null)
                                o["key"] = x.KeyColumn;
                            if (x.ProjectColumn != null)
                                o["project"] = x.ProjectColumn;
                            return (JsonNode)o;
                        })
                        .ToArray()
                ),
            },
            ConverterKind.ModelId => new JsonObject { ["type"] = "modelId" },
            _ => new JsonObject { ["type"] = c.Kind.ToString().ToLowerInvariant() },
        };

    private static JsonArray StringArray(IEnumerable<string> items) =>
        new(items.Select(t => (JsonNode)JsonValue.Create(t)!).ToArray());
}
