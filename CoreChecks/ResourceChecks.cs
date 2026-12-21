using SaintCoinach.Ex;
using ARealmReversed = SaintCoinach.ARealmReversed;
using SaintCoinach.Xiv;

internal static class ResourceChecks
{
    private static void Check(bool ok, string message)
    {
        if (!ok)
            throw new InvalidDataException(message);
    }

    public static void Run(ARealmReversed game)
    {
        var tables = game.Tables;
        var assembly = typeof(Item).Assembly;
        Check(
            !assembly.GetReferencedAssemblies().Any(a => a.Name.StartsWith("EntityFramework"))
                && !assembly
                    .GetTypes()
                    .Any(t => t.Namespace == "SaintCoinach.Libra" || t.Name == "DutyLootCatalog"),
            "external data dependencies"
        );
        var slots = tables.EquipSlotCategory.ToArray();
        Check(
            slots.Any(c => c.BlockedSlots.Any())
                && slots.All(c => !c.BlockedSlots.Intersect(c.PossibleSlots).Any()),
            "slot signs"
        );
        var packDirectory = Path.Combine(game.ClientPath(game.DefaultLanguage), "ffxiv");
        bool sheetsOnly = Directory
            .EnumerateFiles(packDirectory, "*.index")
            .Select(Path.GetFileName)
            .SequenceEqual(new[] { "0a0000.win32.index" });
        var sampled = new HashSet<EquipmentSlot>();
        int stats = 0,
            ceilings = 0,
            gear = 0;
        foreach (var item in tables.Item)
        {
            if (item.EquipSlotCategory is not { } category)
                continue;
            gear++;
            foreach (var stat in item.GetEquipmentStats().Values)
            {
                Check(
                    double.IsFinite(stat.Normal)
                        && double.IsFinite(stat.HighQuality)
                        && (item.CanBeHq || stat.Normal == stat.HighQuality),
                    "stat quality"
                );
                stats++;
                if (item.EstimateMeld(stat.Parameter.RowId) is { } estimate)
                {
                    Check(
                        estimate.Present == stat.Normal && estimate.Remaining >= 0,
                        "meld estimate"
                    );
                    ceilings++;
                }
            }
            if (sheetsOnly || item.ModelMain.IsEmpty || sampled.Count == 12)
                continue;
            foreach (var slot in category.PossibleSlots)
            {
                if (sampled.Contains(slot) || item.OpenModel(slot, 101) is not { } model)
                    continue;
                var definition = model.ReadDefinition();
                Check(
                    definition.File == model.File
                        && definition.BoneLists.All(b =>
                            b.Bones.Take((int)b.ActualCount)
                                .All(index => index < definition.Header.BoneCount)
                        ),
                    $"model {item.RowId} {slot}"
                );
                var mesh = definition
                    .GetModel(definition.AvailableQualities.First())
                    .Meshes.First();
                Check(mesh.Vertices.Length > 0 && mesh.Indices.Length > 0, "mesh data");
                sampled.Add(slot);
            }
        }
        Console.WriteLine(
            $"{game.DefaultLanguage}: {gear} gear rows, {stats} stats, {ceilings} estimates, models {string.Join(",", sampled)}"
        );
        Check(ceilings > 0 && gear > 0, "stat coverage");
        if (!sheetsOnly)
        {
            Check(sampled.Count == 12, "model coverage");
            var monster = tables.ModelChara.Select(m => m.OpenModel()).First(m => m != null);
            Check(monster.ReadDefinition().File == monster.File, "monster model");
        }

        var maps = tables.Map.Where(m => m.FloorIndex != null && m.TerritoryType != null).ToArray();
        foreach (var map in maps)
        {
            var related = map.TerritoryType.GetRelatedMap(map.FloorIndex.Value);
            Check(
                related.FloorIndex == map.FloorIndex
                    && related.TerritoryType.RowId == map.TerritoryType.RowId,
                "floor"
            );
        }
        if (sheetsOnly)
        {
            Console.WriteLine(
                $"EXD-only client: checked {maps.Length} floor links, skipped model and texture files"
            );
            return;
        }
        foreach (bool small in new[] { false, true })
        {
            var texture =
                maps.Select(m => m.OpenTexture(small)).FirstOrDefault(m => m?.Mask != null)
                ?? maps.Select(m => m.OpenTexture(small)).FirstOrDefault(m => m != null);
            if (texture == null)
            {
                Check(small, "missing medium textures");
                Console.WriteLine($"No separate small texture in {maps.Length} maps");
                continue;
            }
            Console.WriteLine($"small={small} mask={texture.Mask != null}");
            var pixels = texture.Decode();
            var unmasked = texture.Decode(false);
            Check(
                pixels.Bgra.Length == pixels.Width * pixels.Height * 4 && pixels.Bgra.Length > 0,
                "texture size"
            );
            for (int i = 3; i < pixels.Bgra.Length; i += 4)
                Check(pixels.Bgra[i] == unmasked.Bgra[i], "mask alpha");
            Console.WriteLine($"{maps.Length} floor links, map {pixels.Width}x{pixels.Height}");
        }
    }
}
