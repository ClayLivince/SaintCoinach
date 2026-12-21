using System.Collections.Generic;
using System.IO;
using System.Linq;
using SaintCoinach.Ex;

namespace SaintCoinach.Cmd;

public sealed class CommandContext
{
    public ARealmReversed Game { get; }
    public ExCollection GameData { get; private set; }
    public IO.PackCollection Packs => GameData.Packs;
    public Language Language => GameData.Language;
    public string GameVersion { get; private set; }

    public CommandContext(ARealmReversed game, Language language)
    {
        Game = game;
        SetLanguage(language);
    }

    public void SetLanguage(Language language)
    {
        var data = Game.GameData.In(language);
        var version = Path.Combine(Game.ClientPath(language), "..", "ffxivgame.ver");
        var label = File.Exists(version) ? File.ReadAllText(version).Trim() : "";
        GameVersion =
            label.Length > 0
            && label.Any(char.IsDigit)
            && label.All(c => char.IsDigit(c) || c == '.')
                ? label
                : Game.LayoutSignature(language);
        GameData = data;
    }

    internal Dictionary<int, string> ColumnNames(string name)
    {
        var check = GameData.CheckSheet(name);
        if (!GameData.CanReadSheet(name))
        {
            if (!name.Contains('/'))
                System.Console.Error.WriteLine(
                    $"{name}: {check.Status}, exporting physical columns only."
                );
            return new();
        }
        var sheet = GameData.GetDefinedSheet(name);
        if (sheet.IsInferred)
            System.Console.Error.WriteLine($"{name}: exporting inferred column names.");
        return sheet.Fields.ToDictionary(sheet.GetColumnIndex);
    }
}
