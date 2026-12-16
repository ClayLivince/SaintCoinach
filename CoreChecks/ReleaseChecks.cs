using SaintCoinach.Definitions;
using SaintCoinach.Ex;

internal static class ReleaseChecks
{
    // Fixture: two published revisions of the same Item layout and a TC client with a different Action layout.
    public static void Run(string repository, string previous, string latest, string current, string old)
    {
        static void Check(bool test, string message)
        {
            if (!test) throw new InvalidDataException(message);
        }

        var options = new ReleaseOptions(repository);
        var clients = new[] { new GameClient(current), new GameClient(old) };
        var cn = Language.ChineseSimplified;
        var tc = Language.TraditionalChinese;
        using var game = DefinitionGame.Open(options, cn, clients);
        Check(game.LayoutSignature(cn) != game.LayoutSignature(tc), "Expected distinct client layouts");
        Check(game.CheckSheet("Item", cn).ReleaseCommit == latest, "Current Item is stale");
        Check(game.CheckSheet("Item", tc).ReleaseCommit == latest, "Older client missed a compatible definition");
        Check(game.Items[4729].Name.TraditionalChinese.Length > 0, "Cross-client name lookup failed");
        Check(game.CheckSheet("Action", tc).ReleaseCommit == null && !game.CheckSheet("Action", tc).Compatible,
            "Mismatching Action was accepted");
        Check(game.SpecialShops[1769473].Listing[0].Receives[0].Item?.RowId == 4729, "New object structure unavailable");

        using var pinned = DefinitionGame.Open(options with { Pin = previous, Offline = true }, cn, clients);
        Check(pinned.CheckSheet("Item", tc).ReleaseCommit == previous, "Offline pin not respected");
        Check(pinned.CheckSheet("Action", tc).Status == LayoutStatus.MissingVersion, "Pin fell through to another source");
        Check(game.CheckSheet("Item", tc).ReleaseCommit == latest, "Pin changed a running game");
        try
        {
            _ = new DefinitionReleases(options with { Pin = "unknown", Offline = true });
            throw new Exception("Unknown pin accepted");
        }
        catch (InvalidDataException) { }
        Console.WriteLine("Per-sheet release selection, offline pins, incompatible headers and instance isolation passed.");
    }
}
