using ARealmReversed = SaintCoinach.ARealmReversed;
using System.Diagnostics;
using SaintCoinach.Ex;
using SaintCoinach.Xiv;

static class AccessBenchmarks
{
    public static void Run(string root)
    {
        using var game = new ARealmReversed(Language.None, new GameClient(root));
        var items = game.GameData.GetSheet<Item>();
        var row = items[4729];
        var shop = game.GameData.GetSheet<SaintCoinach.Xiv.SpecialShop>()[1769473];
        Measure("sheet", () => game.GameData.GetSheet<Item>() == null ? 0 : 1);
        Measure("row", () => items[4729].RowId);
        Measure("scalar", () => row.StackSize);
        Measure("name", () => row.Name.ToString().Length);
        Measure("link", () => row.ItemUICategory?.RowId ?? 0);
        Measure("nested", () => shop.Listing[0].Receives[0].Item?.RowId ?? 0);
        Measure("additional", () => row.AdditionalData.Link?.RowId ?? 0, 1000);
    }

    private static void Measure(string name, Func<long> read, int count = 100000)
    {
        long sum = 0;
        for (int i = 0; i < 500; i++)
            sum += read();
        long before = GC.GetAllocatedBytesForCurrentThread();
        long start = Stopwatch.GetTimestamp();
        for (int i = 0; i < count; i++)
            sum += read();
        var elapsed = Stopwatch.GetElapsedTime(start);
        long bytes = GC.GetAllocatedBytesForCurrentThread() - before;
        Console.WriteLine(
            $"{name}: {elapsed.TotalNanoseconds / count:F1} ns {bytes / (double)count:F1} B checksum {sum}"
        );
    }
}
