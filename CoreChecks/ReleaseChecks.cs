using SaintCoinach.Definitions;
using SaintCoinach.Ex;
using ARealmReversed = SaintCoinach.ARealmReversed;

internal static class ReleaseChecks
{
    // Fixture: two published revisions of the same Item layout and a TC client with a different Action layout.
    public static void Run(
        string repository,
        string previous,
        string latest,
        string current,
        string old
    )
    {
        static void Check(bool test, string message)
        {
            if (!test)
                throw new InvalidDataException(message);
        }

        var options = new ReleaseOptions(repository);
        var clients = new[] { new GameClient(current), new GameClient(old) };
        var cn = Language.ChineseSimplified;
        var tc = Language.TraditionalChinese;
        using var game = ARealmReversed.Open(options, cn, clients);
        Check(
            game.LayoutSignature(cn) != game.LayoutSignature(tc),
            "Expected distinct client layouts"
        );
        Check(
            game.GameData.In(cn).CheckSheet<SaintCoinach.Xiv.Item>().ReleaseCommit == latest,
            "Current Item is stale"
        );
        Check(
            game.GameData.In(tc).CheckSheet<SaintCoinach.Xiv.Item>().ReleaseCommit == latest,
            "Older client missed a compatible definition"
        );
        Check(
            game.GameData.GetSheet<SaintCoinach.Xiv.Item>()[4729].Name.TraditionalChinese.Length
                > 0,
            "Cross-client name lookup failed"
        );
        Check(
            game.GameData.In(tc).CheckSheet<SaintCoinach.Xiv.Action>().ReleaseCommit == null
                && !game.GameData.In(tc).CheckSheet<SaintCoinach.Xiv.Action>().Compatible,
            "Mismatching Action was accepted"
        );
        Check(
            game.GameData.GetSheet<SaintCoinach.Xiv.SpecialShop>()[1769473]
                .Listing[0]
                .Receives[0]
                .Item?.RowId == 4729,
            "New object structure unavailable"
        );

        using var pinned = ARealmReversed.Open(
            options with
            {
                Pin = previous,
                Offline = true,
            },
            cn,
            clients
        );
        Check(
            pinned.GameData.In(tc).CheckSheet<SaintCoinach.Xiv.Item>().ReleaseCommit == previous,
            "Offline pin not respected"
        );
        Check(
            pinned.GameData.In(tc).CheckSheet<SaintCoinach.Xiv.Action>().Status
                == LayoutStatus.MissingVersion
                && !pinned.GameData.In(tc).CanReadSheet<SaintCoinach.Xiv.Action>(),
            "Pin fell through to another source"
        );
        Check(
            game.GameData.In(tc).CheckSheet<SaintCoinach.Xiv.Item>().ReleaseCommit == latest,
            "Pin changed a running game"
        );
        try
        {
            _ = new DefinitionReleases(options with { Pin = "unknown", Offline = true });
            throw new Exception("Unknown pin accepted");
        }
        catch (InvalidDataException) { }
        Console.WriteLine(
            "Per-sheet release selection, offline pins, incompatible headers and instance isolation passed."
        );
    }
}
