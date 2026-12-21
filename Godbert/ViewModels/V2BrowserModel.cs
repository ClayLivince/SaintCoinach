using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godbert.Commands;
using SaintCoinach.Definitions;
using SaintCoinach.Ex;

namespace Godbert.ViewModels;

public sealed class V2BrowserModel : ObservableBase, IDisposable
{
    private SaintCoinach.ARealmReversed game;
    private int generation, request;
    private Language language;
    private string filter = "";
    private bool issuesOnly;
    private DefinitionCheck selected;
    private IReadOnlyList<DefinitionCheck> reports = Array.Empty<DefinitionCheck>();

    public string ClientPaths { get; set; } = "";
    private string definitions = Environment.GetEnvironmentVariable("SAINTCOINACH_DEFINITIONS") ?? "";
    public string Definitions {
        get => definitions;
        set { definitions = value ?? ""; OnPropertyChanged(nameof(Definitions)); }
    }
    public string RowKey { get; set; } = "";
    public string Status { get; private set; } = "Choose a client and load definitions.";
    public string Detail { get; private set; } = "";
    public string RowStatus { get; private set; } = "";
    public IEnumerable<Language> Languages => game?.Languages ?? Array.Empty<Language>();
    public IEnumerable<DefinitionCheck> Reports => reports.Where(r =>
        (!issuesOnly || !r.Compatible) && r.Sheet.Contains(filter, StringComparison.OrdinalIgnoreCase));
    public record Cell(int Column, string Field, string Raw, string Converted);
    public IReadOnlyList<Cell> Cells { get; private set; } = Array.Empty<Cell>();
    public DelegateCommand Reload { get; }
    public DelegateCommand Read { get; }

    public V2BrowserModel()
    {
        Reload = new DelegateCommand(async () => await LoadAsync(ClientPaths));
        Read = new DelegateCommand(async () => await ReadAsync());
    }

    public Language Language {
        get => language;
        set {
            if (game == null || !game.Languages.Contains(value) || value == language) return;
            language = value;
            OnPropertyChanged(nameof(Language));
            ShowReports();
        }
    }
    public string Filter {
        get => filter;
        set { filter = value ?? ""; OnPropertyChanged(nameof(Reports)); }
    }
    public bool IssuesOnly {
        get => issuesOnly;
        set { issuesOnly = value; OnPropertyChanged(nameof(Reports)); }
    }
    public DefinitionCheck Selected {
        get => selected;
        set {
            selected = value;
            OnPropertyChanged(nameof(Selected));
            ClearRow();
            Detail = value == null ? "" : string.Join(Environment.NewLine,
                new[] { $"{value.Sheet}    {value.Status}    {value.Fingerprint}", value.ReleaseBranch, value.ReleaseCommit, value.Difference?.Summary }
                .Concat(value.Issues.Select(i => i.Message)).Concat(value.Difference?.Details ?? Array.Empty<string>())
                .Where(t => !string.IsNullOrEmpty(t)));
            OnPropertyChanged(nameof(Detail));
        }
    }

    private void ClearRow()
    {
        request++;
        Cells = Array.Empty<Cell>();
        RowStatus = "";
        OnPropertyChanged(nameof(Cells));
        OnPropertyChanged(nameof(RowStatus));
    }

    private void ShowReports()
    {
        var name = Selected?.Sheet;
        reports = game.CheckLayouts(language);
        var absent = reports.Count(c => c.Status == LayoutStatus.Absent);
        var valid = reports.Count(c => c.Compatible);
        Status = $"{language}   ·   {valid} compatible, {reports.Count - valid - absent} issues, {absent} absent   ·   {game.DefinitionSource}" + (game.ReleaseWarnings.Count > 0 ? $" ({game.ReleaseWarnings.Count} warnings)" : "");
        OnPropertyChanged(nameof(Status));
        OnPropertyChanged(nameof(Reports));
        Selected = Reports.FirstOrDefault(r => r.Sheet == name) ?? Reports.FirstOrDefault(r => !r.Compatible && r.Status != LayoutStatus.Absent)
            ?? Reports.FirstOrDefault(r => !r.Compatible)
            ?? Reports.FirstOrDefault(r => r.Sheet == "Item") ?? Reports.FirstOrDefault();
    }

    public async Task LoadAsync(string paths)
    {
        int id = ++generation;
        ClientPaths = paths;
        OnPropertyChanged(nameof(ClientPaths));
        string directory = Definitions.Trim().Trim('"');
        var clients = paths.Split('|', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
            .Select(p => new GameClient(p.Trim('"'))).ToArray();
        game?.Dispose();
        game = null;
        Selected = null;
        reports = Array.Empty<DefinitionCheck>();
        OnPropertyChanged(nameof(Reports));
        OnPropertyChanged(nameof(Languages));
        Status = "Checking EXH layouts…";
        OnPropertyChanged(nameof(Status));
        try {
            var next = await Task.Run(() => {
                var result = new SaintCoinach.ARealmReversed(directory, Language.None, clients);
                try {
                    foreach (var source in result.Languages.GroupBy(result.ClientPath))
                        result.CheckLayouts(source.First());
                    return result;
                }
                catch { result.Dispose(); throw; }
            });
            if (id != generation) { next.Dispose(); return; }
            game = next;
            language = next.DefaultLanguage;
            OnPropertyChanged(nameof(Languages));
            OnPropertyChanged(nameof(Language));
            ShowReports();
        }
        catch (Exception ex) {
            if (id != generation) return;
            Status = ex.GetBaseException().Message;
            OnPropertyChanged(nameof(Status));
        }
    }

    public async Task ReadAsync()
    {
        ClearRow();
        int id = request;
        var current = game;
        var lang = language;
        var check = Selected;
        var key = RowKey.Trim();
        if (current == null || check?.Compatible != true) {
            RowStatus = "Select a compatible sheet first.";
            OnPropertyChanged(nameof(RowStatus));
            return;
        }
        RowStatus = "Reading…";
        OnPropertyChanged(nameof(RowStatus));
        try {
            var result = await Task.Run(() => {
                var sheet = current.GameData.In(lang).GetDefinedSheet(check.Sheet);
                var parts = key.Split('.');
                if (parts.Length > 2 || (!sheet.HasSubrows && parts.Length != 1))
                    throw new FormatException("Enter a RowId or RowId.SubRowId.");
                int rowId = key.Length == 0 ? sheet.Keys.First() : int.Parse(parts[0]);
                var row = sheet[rowId];
                if (sheet.HasSubrows)
                    row = parts.Length == 1 ? row.Subrows.First() : sheet[rowId, int.Parse(parts[1])];
                var cells = new List<Cell>();
                foreach (var field in sheet.Fields) {
                    if (id != System.Threading.Volatile.Read(ref request)) break;
                    var value = row[field];
                    var raw = value.Raw?.ToString() ?? "";
                    var converted = value.Value switch {
                        DefinedValue link => $"{link.Sheet.Name}#{link.RowId} {link.DefaultField?.Raw}",
                        IconReference icon => icon.Path,
                        var other => other?.ToString() ?? ""
                    };
                    cells.Add(new Cell(value.Column, field, raw, converted == raw ? "" : converted));
                }
                string label = row.SubId is int sub ? $"{rowId}.{sub}" : rowId.ToString();
                return (label, cells);
            });
            if (id != request) return;
            RowStatus = $"{check.Sheet}#{result.label}   ·   {result.cells.Count} fields";
            Cells = result.cells;
            OnPropertyChanged(nameof(Cells));
        }
        catch (Exception ex) {
            if (id != request) return;
            RowStatus = ex.GetBaseException().Message;
        }
        OnPropertyChanged(nameof(RowStatus));
    }

    public void Dispose()
    {
        generation++;
        request++;
        game?.Dispose();
        game = null;
    }
}
