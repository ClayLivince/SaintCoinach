using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using SaintCoinach.Definitions;
using SaintCoinach.Ex;

namespace SaintCoinach.Cmd;

internal static class V2Command
{
    private const string Usage = """
        SaintCoinach.Cmd check --game <client> [--details]
        SaintCoinach.Cmd read <sheet> <id[.sub]> <field> --game <client>
        SaintCoinach.Cmd csv <sheet> --game <client> [--out <new-file>]
        SaintCoinach.Cmd shop <id> --game <client> [--details]
        Repeat --game for multiple clients. Optional --lang en|ja|fr|de|chs|tc|ko and --defs <directory>.
        Use --repo <Git URL, local repo or bundle> [--offline] [--pin release/<batch>|<commit>] instead of --defs.
        check prints physical client signatures and the selected commits. --details includes per-sheet origins.
        read shows every installed language unless --lang is supplied. CSV exports named fields as raw values.
        """;

    private static string Summary(IEnumerable<DefinitionCheck> checks) =>
        string.Join(", ", checks.GroupBy(c => c.Status).Select(g => $"{g.Key} {g.Count()}"));

    public static int Run(string[] args)
    {
        Console.OutputEncoding = new UTF8Encoding(false);
        if (args.Length == 0 || args[0] is "-h" or "--help" or "help") {
            Console.WriteLine(Usage);
            return 0;
        }
        try {
            var clients = new List<GameClient>();
            var parameters = new List<string>();
            string defs = Environment.GetEnvironmentVariable("SAINTCOINACH_DEFINITIONS"), output = null;
            Language language = Language.None;
            string repo = Environment.GetEnvironmentVariable("SAINTCOINACH_DEFINITION_REPO");
            string pin = Environment.GetEnvironmentVariable("SAINTCOINACH_DEFINITION_PIN");
            bool details = false, offline = false, explicitDefs = false, explicitRepo = false;
            for (int i = 0; i < args.Length; i++) {
                string Next() => i + 1 < args.Length ? args[++i] : throw new ArgumentException($"Missing value for {args[i]}.");
                switch (args[i]) {
                    case "--game": clients.Add(new GameClient(Next())); break;
                    case "--defs": defs = Next(); explicitDefs = true; break;
                    case "--repo": repo = Next(); explicitRepo = true; break;
                    case "--offline": offline = true; break;
                    case "--pin": pin = Next(); break;
                    case "--lang": language = LanguageExtensions.GetFromCode(Next()); break;
                    case "--out": output = Next(); break;
                    case "--details": details = true; break;
                    default: parameters.Add(args[i]); break;
                }
            }
            if (clients.Count == 0 || language == Language.Unsupported || parameters.Count == 0 ||
                (output != null && parameters[0] != "csv")) throw new ArgumentException(Usage);
            if (explicitRepo && explicitDefs) throw new ArgumentException("Choose --repo or --defs.");
            bool useGit = explicitRepo || (string.IsNullOrWhiteSpace(defs) && !string.IsNullOrWhiteSpace(repo));
            if (!useGit && (offline || args.Contains("--pin"))) throw new ArgumentException("--offline and --pin require a repository.");
            using var game = useGit
                ? ARealmReversed.Open(new ReleaseOptions(repo, pin, offline), language, clients.ToArray())
                : new ARealmReversed(defs, language, clients.ToArray());
            if (useGit) Console.Error.WriteLine(game.DefinitionSource);
            foreach (var warning in game.ReleaseWarnings) Console.Error.WriteLine(warning);
            var requested = game.Clients
                .SelectMany(client => client.Languages
                    .Where(l => language == Language.None || l == language)
                    .Select(client.In))
                .ToArray();
            string Label(ExCollection view) => requested.Count(v => v.Language == view.Language) == 1
                ? view.Language.ToString()
                : $"{view.Language} [{view.Client.Path}]";
            if (parameters[0] is "csv" or "shop" && requested.Count(v => v.Language == game.DefaultLanguage) > 1)
                throw new ArgumentException("Multiple clients provide the selected language. Specify one --game for this command.");
            switch (parameters.ToArray()) {
                case ["check"]:
                    bool ok = true;
                    foreach (var route in requested.GroupBy(view => view.Client)) {
                        var client = route.Key;
                        var checks = client.CheckLayouts();
                        Console.WriteLine($"{client.Path} ({string.Join(", ", route.Select(view => view.Language))}) — {Summary(checks)}");
                        Console.WriteLine($"Client {client.Edition} {client.Build}");
                        Console.WriteLine($"EXH {client.LayoutSignature}");
                        foreach (var group in checks.Where(c => c.Compatible).GroupBy(c => c.ReleaseCommit))
                            Console.WriteLine($"  {group.Key ?? (useGit ? "embedded" : game.DefinitionSource)}: {group.Count()} sheets");
                        if (details)
                            foreach (var c in checks.Where(c => c.ReleaseCommit != null))
                                Console.WriteLine($"{c.Sheet}\t{c.ReleaseBranch}\t{c.ReleaseCommit}");
                        foreach (var check in checks.Where(c => !c.Compatible)) {
                            ok = false;
                            Console.WriteLine($"{check.Sheet}\t{check.Status}\t{check.Difference?.Summary ?? check.Issues.FirstOrDefault()?.Message}");
                            if (details && check.Difference != null)
                                foreach (var line in check.Difference.Details) Console.WriteLine($"  {line}");
                        }
                    }
                    return ok ? 0 : 1;
                case ["read", var sheetName, var key, var field]:
                    var parts = key.Split('.');
                    if (parts.Length > 2) throw new ArgumentException(Usage);
                    int id = int.Parse(parts[0], CultureInfo.InvariantCulture);
                    int? sub = parts.Length == 2 ? int.Parse(parts[1], CultureInfo.InvariantCulture) : null;
                    bool complete = true;
                    foreach (var view in requested) {
                        var lang = Label(view);
                        var check = view.CheckSheet(sheetName);
                        if (!view.CanReadSheet(sheetName)) {
                            Console.Error.WriteLine($"{lang}\t{sheetName} {check.Status} {check.Difference?.Summary}");
                            complete = false;
                            continue;
                        }
                        var sheet = view.GetDefinedSheet(sheetName);
                        if (sheet.IsInferred)
                            Console.Error.WriteLine($"{lang}\t{sheetName}: inferred column mapping.");
                        if (!sheet.TryGetRow(id, out var row, sub) || !sheet.Fields.Contains(field) || (sheet.HasSubrows && sub == null)) {
                            Console.Error.WriteLine($"{lang}\tMissing row, subrow or field {sheetName}#{key}.{field}");
                            complete = false;
                            continue;
                        }
                        var cell = row[field];
                        var display = cell.Value is DefinedValue link
                            ? $"{link.Sheet.Name}#{link.RowId} {link.DefaultField?.Raw}" : cell.Value.ToString();
                        Console.WriteLine($"{lang}\t{cell.Column}\t{display}");
                    }
                    return complete ? 0 : 1;
                case ["shop", var shopId]:
                    var shop = game.GameData.GetSheet<Xiv.SpecialShop>()[int.Parse(shopId, CultureInfo.InvariantCulture)];
                    foreach (var offer in shop.Offers) {
                        foreach (var reward in offer.Rewards)
                            if (reward.Item is { } item)
                                Console.WriteLine($"{offer.Index}\t{item.RowId}\t{reward.ReceiveCount}\t{item.Name}");
                        if (details)
                            foreach (var cost in offer.Costs)
                                Console.WriteLine($"  cost {cost.Count} x {cost.Item?.Name.ToString() ?? "unresolved"} (raw {cost.RawId}, type {cost.CostType}, collectability {cost.Collectability})");
                    }
                    return 0;
                case ["csv", var table]:
                    var data = game.GameData.GetDefinedSheet(table);
                    if (data.IsInferred)
                        Console.Error.WriteLine($"{table}: exporting inferred column names.");
                    if (output == null) Export(data, Console.Out);
                    else {
                        using var stream = new FileStream(output, FileMode.CreateNew, FileAccess.Write);
                        using var writer = new StreamWriter(stream, new UTF8Encoding(false));
                        Export(data, writer);
                    }
                    return 0;
                default: throw new ArgumentException(Usage);
            }
        }
        catch (Exception ex) {
            Console.Error.WriteLine(ex.GetBaseException().Message);
            return 2;
        }
    }

    private static void Export(DefinedSheet sheet, TextWriter writer)
    {
        static string Quote(string value) => "\"" + value.Replace("\"", "\"\"") + "\"";
        var names = sheet.Fields.ToArray();
        writer.Write(sheet.HasSubrows ? "RowId,SubRowId" : "RowId");
        foreach (var name in names) writer.Write("," + Quote(name));
        writer.WriteLine();
        foreach (var key in sheet.Keys) {
            var root = sheet[key];
            IEnumerable<DefinedValue> rows = sheet.HasSubrows ? root.Subrows : new[] { root };
            foreach (var row in rows) {
                writer.Write(key);
                if (sheet.HasSubrows) writer.Write("," + row.SubId);
                foreach (var name in names) writer.Write("," + Quote(Convert.ToString(row[name].Raw, CultureInfo.InvariantCulture) ?? ""));
                writer.WriteLine();
            }
        }
    }
}
