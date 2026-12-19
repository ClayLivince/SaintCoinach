using System.Collections.Generic;
using System.IO;
using System.Linq;
using SaintCoinach.Definitions;
using SaintCoinach.Ex;
using SaintCoinach.Xiv;

namespace SaintCoinach.Cmd;

public sealed class CommandContext
{
    public DefinitionGame Game { get; }
    public ExCollection GameData { get; }
    public IO.PackCollection Packs => GameData.PackCollection;
    public Language Language => GameData.ActiveLanguage;
    public SheetCatalog Tables => Game.Tables.In(Language);
    public string GameVersion { get; }

    public CommandContext(DefinitionGame game, Language language)
    {
        Game = game;
        GameData = game.GetExcel(language);
        GameData.ActiveLanguage = language;
        var version = Path.Combine(game.ClientPath(language), "..", "ffxivgame.ver");
        var label = File.Exists(version) ? File.ReadAllText(version).Trim() : "";
        GameVersion = label.Length > 0 && label.Any(char.IsDigit) && label.All(c => char.IsDigit(c) || c == '.')
            ? label : game.LayoutSignature(language);
    }

    internal Dictionary<int, string> ColumnNames(string name)
    {
        var check = Game.CheckSheet(name, Language);
        if (!check.Compatible)
        {
            if (!name.Contains('/'))
                System.Console.Error.WriteLine($"{name}: {check.Status}, exporting physical columns only.");
            return new();
        }
        var sheet = Game.GetSheet(name, Language);
        return sheet.Fields.ToDictionary(sheet.GetColumnIndex);
    }
}