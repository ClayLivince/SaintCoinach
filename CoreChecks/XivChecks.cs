using SaintCoinach.Ex;
using SaintCoinach.Xiv;
using ARealmReversed = SaintCoinach.ARealmReversed;

internal static class XivChecks
{
    static void Check(bool ok, string message)
    {
        if (!ok)
            throw new InvalidDataException(message);
    }

    private static void CheckShopsAndQuests(ARealmReversed game)
    {
        var t = game.Tables;
        var gil = t.GilShop.SelectMany(s => s.Offers).ToArray();
        var gc = t.GCShop.SelectMany(s => s.Offers).ToArray();
        var fc = t.FccShop.SelectMany(s => s.Offers).ToArray();
        var disposal = t.DisposalShop.SelectMany(s => s.Offers).ToArray();
        Check(gil.Length > 0 && gil.All(o => o.Price == o.Item!.PriceMid), "gil prices");
        Check(t.GilShop.First(s => s.Offers.Any()).Currency != null, "gil currency");
        Check(
            gc.Length > 0
                && t.GCShop.Where(s => s.Offers.Any()).All(s => s.GrandCompany?.SealItem != null),
            "seals"
        );
        Check(
            fc.Any(o => o.Cost > 0) && disposal.Any(o => o.ItemDisposed != null),
            "company/disposal"
        );
        int vendorLinks = 0,
            menus = 0;
        foreach (var shop in t.GilShop.Cast<TypedRecord>().Concat(t.SpecialShop))
        {
            var vendors = (shop is GilShop g ? g.Vendors : ((SpecialShop)shop).Vendors)
                .Select(v => v.RowId)
                .ToArray();
            var direct = t.FindNpcsWithData(shop.RowId).Select(v => v.RowId).ToArray();
            foreach (int id in direct)
                Check(
                    t.ENpcBase[id].ENpcData.Any(v => Convert.ToInt32(v.Raw) == shop.RowId),
                    "NPC source"
                );
            Check(
                !direct.Except(vendors).Any() && vendors.Distinct().Count() == vendors.Length,
                "NPC index"
            );
            vendorLinks += vendors.Length;
            menus += vendors.Length - direct.Length;
        }
        Console.WriteLine(
            $"{game.DefaultLanguage}: gil {gil.Length}, GC {gc.Length}, FC {fc.Length}, disposal {disposal.Length}, vendor links {vendorLinks} ({menus} indirect)"
        );
        Check(vendorLinks > 0 && menus > 0, "shop menus");

        var opponents = t.TripleTriad.Where(o => o.Cards.Any()).ToArray();
        var npcCount = opponents.Sum(o => o.Opponents.Count());
        var locations = opponents
            .SelectMany(o => o.Opponents)
            .SelectMany(n => n.Locations)
            .Count(l => l.Position != null);
        var cards = opponents.SelectMany(o => o.Cards).DistinctBy(c => c.RowId).ToArray();
        Check(
            cards.Length > 0
                && cards.All(c => c.Stats != null && c.CardIcon != null && c.PlateIcon != null),
            "card data"
        );
        Check(
            npcCount > 0 && locations > 0 && opponents.Any(o => o.RewardItems.Any()),
            "card opponents"
        );
        Console.WriteLine(
            $"{opponents.Length} decks, {cards.Length} cards, {npcCount} opponents, {locations} map positions"
        );

        int quests = 0,
            previous = 0,
            issuers = 0,
            targets = 0,
            gates = 0,
            missing = 0;
        var counts = new Dictionary<string, int>();
        foreach (var quest in t.Quest)
        {
            quests++;
            var prior = quest.PreviousQuests.Select(q => q.RowId).ToArray();
            Check(
                prior.SequenceEqual(
                    new[] { quest.PreviousQuest_0, quest.PreviousQuest_1, quest.PreviousQuest_2 }
                        .OfType<Quest>()
                        .Select(q => q.RowId)
                ),
                "previous quest slots"
            );
            previous += prior.Length;
            gates += quest.JobRequirements.Count();
            if (quest.IssuerNpc != null)
                issuers++;
            if (quest.TargetNpc != null)
                targets++;
            foreach (var reward in quest.ItemRewards)
            {
                counts[reward.Mode] = counts.GetValueOrDefault(reward.Mode) + 1;
                if (reward.Item == null)
                    missing++;
                Check(
                    reward.Mode != "classJob" || reward.Category != null,
                    $"job reward {quest.RowId}"
                );
                Check(
                    reward.Mode != "rank" || reward.AmountsByRank?.Max() == reward.Amount,
                    "rank amounts"
                );
                Check(
                    reward.Mode != "tomestone"
                        || reward.Item?.RowId == quest.TomestoneReward.Link?.RowId,
                    "stone projection"
                );
                Check(
                    reward.RawId == 0 || reward.Item != null,
                    $"unresolved {quest.RowId} {reward.Mode} {reward.RawId}"
                );
            }
        }
        Console.WriteLine(
            $"{quests} quests, {previous} prerequisites, {gates} job gates, {issuers} issuers, {targets} targets, {missing} unresolved, "
                + string.Join(", ", counts.Select(kv => $"{kv.Key} {kv.Value}"))
        );
        Check(previous > 0 && gates > 0 && issuers > 0 && targets > 0, "quest conditions");
        foreach (
            var mode in new[]
            {
                "classJob",
                "rank",
                "all",
                "one",
                "male",
                "female",
                "tomestone",
                "onePerDay",
            }
        )
            Check(counts.ContainsKey(mode), mode);
    }

    public static void Run(string path)
    {
        using var game = new ARealmReversed(null, Language.None, new GameClient(path));
        Check(
            typeof(Item).Assembly == typeof(ARealmReversed).Assembly
                && typeof(Item).Namespace == "SaintCoinach.Xiv",
            "XIV namespace"
        );
        var issuer = game
            .GameData.GetSheet<Quest>()
            .Select(q => q.IssuerNpc)
            .OfType<ENpcResident>()
            .First(n => n.Locations.Any(l => l.PlaceName != null));
        Check(
            issuer.Locations.First(l => l.PlaceName != null).Object.Link?.RowId == issuer.RowId,
            "issuer location"
        );
        var repaired = game
            .GameData.GetSheet<SaintCoinach.Xiv.Item>()
            .First(i => i.RepairItem != null);
        Check(repaired.RepairItem.RowId == repaired.ItemRepair.Item.RowId, "repair item");
        Check(
            game.Tables.GilShopItem.First(g => g.Item != null) is { } offer
                && offer.ToString() == offer.Item.ToString(),
            "linked display name"
        );
        RestoredChecks.Run(game);
        ResourceChecks.Run(game);
        CombatChecks.Run(game);
        ActivityChecks.Run(game);
        CheckShopsAndQuests(game);
        CheckCurrencyAndGathering(game);
        var items = game.GameData.GetSheet<Item>();
        Check(
            items[3601].Name.ToString() == game.Tables.Item[3601].Name.ToString(),
            "generic Item access"
        );
        Check(game.GameData.GetSubrowSheet<GilShopItem>().First().SubId != null, "generic subrow");
        Check(
            typeof(TypedRecord).Namespace == "SaintCoinach.Ex"
                && ReferenceEquals(game.GameData, items[3601].GameData)
                && ReferenceEquals(items, game.Tables.Item)
                && ReferenceEquals(items, items.In(game.DefaultLanguage)),
            "typed access must share the language-bound collection"
        );
        Check(
            items[3601].GetEquipmentStats()[72] is { Normal: 26, HighQuality: 29 },
            "additive equipment bonus"
        );
        Check(
            items[52609].EstimateMeld(5) is { Maximum: 139, Present: 139, Remaining: 0 },
            "named gear factors"
        );
        Check(
            items[52609].EstimateMeld(-1) == null && items[4729].EstimateMeld(5) == null,
            "unsupported gear"
        );
        Check(
            items[47701].GetEffect().Bonuses.Single()
                is { Value: 20, Limit: 31600, IsRelative: true },
            "HP potion"
        );
        Check(
            items[47701].GetEffect(true).Bonuses.Single() is { Value: 25, Limit: 39500 },
            "HQ potion"
        );
        Check(
            items[4563].GetEffect().Bonuses.Count == 2 && items[4563].GetEffect(true) == null,
            "combined recovery"
        );
        Check(
            items[16911].GetEffect(true).Bonuses.Single()
                is { Value: 200, IsRelative: false, Limit: null },
            "GP recovery"
        );
        Check(
            items[49238].GetEffect(true).Bonuses.Single() is { Value: 10, Limit: 541 },
            "tincture"
        );
        var food = items[49247].GetEffect(true);
        Check(
            food.Duration == TimeSpan.FromMinutes(30)
                && food.Bonuses.Count == 3
                && food.Bonuses[0] is { Value: 10, Limit: 151 },
            "meal"
        );
        int actions = 0,
            recipes = 0,
            crystals = 0,
            books = 0;
        foreach (var action in game.Tables.ItemAction)
        {
            var kind = action.ActionKind;
            if (
                kind == null
                || game.Rules.Lookup("actionTargets", kind) != "ItemFood"
                    && game.Rules.Lookup("recoveryParams", kind) == null
            )
                continue;
            Check(
                action.GetEffect() != null && action.GetEffect(true) != null,
                $"action {action.RowId}"
            );
            actions++;
        }
        foreach (var recipe in game.Tables.Recipe)
        {
            if (recipe.ItemResult == null)
                continue;
            Check(recipe.ClassJob != null && recipe.Requirements != null, $"recipe {recipe.RowId}");
            if (recipe.SecretRecipeBook != null && recipe.UnlockItem != null)
                books++;
            var materials = recipe.Materials.ToArray();
            foreach (var m in materials)
            {
                Check(
                    m.Amount > 0 && double.IsFinite(m.QualityPerItem),
                    $"material {recipe.RowId}"
                );
                if (m.IsCrystal)
                {
                    Check(m.QualityPerItem == 0, "crystal quality");
                    crystals++;
                }
            }
            recipes++;
        }
        Check(
            game.Tables.CraftType[0].ClassJob?.RowId == 8
                && game.Tables.Recipe.Any(r => r.ItemResult != null && r.CraftType?.RowId == 0)
                && items[1].ItemAction == null,
            "zero link policy"
        );
        Check(recipes > 0 && books > 0 && crystals > 0 && actions > 0, "empty data");
        Console.WriteLine(
            $"{game.DefaultLanguage}: {actions} consumable actions, {recipes} recipes, {crystals} crystal slots, {books} book recipes"
        );
    }

    private static void CheckCurrencyAndGathering(ARealmReversed game)
    {
        var tables = game.Tables;
        var currency = tables.GetTomestones();
        var ids = tables
            .TomestonesItem.Where(t => t.Tomestones != null)
            .ToDictionary(t => t.Tomestones.RowId, t => t.Item.RowId);
        Check(
            currency.Poetics?.Item?.RowId == ids[1]
                && currency.Previous?.Item?.RowId == ids[2]
                && currency.Current?.Item?.RowId == ids[3],
            "tomestone roles"
        );
        Check(currency.BySlot(0) == null && currency.BySlot(999) == null, "invalid currency");
        var roulette = tables.ContentRoulette[3].TomestoneRewards.ToArray();
        Check(
            roulette.Select(r => r.Item?.RowId).SequenceEqual(new int?[] { ids[1], ids[2], ids[3] })
                && roulette.Select(r => r.Amount).SequenceEqual(new[] { 350, 100, 50 }),
            "roulette rewards"
        );
        Check(
            tables.InstanceContent[37007].TomestoneRewards.Single().Item?.RowId == ids[3],
            "final boss C"
        );
        int duties = 0,
            bosses = 0;
        foreach (var duty in tables.InstanceContent)
        {
            var rewards = duty.TomestoneRewards.ToArray();
            var boss = duty.Boss.Sum(b => b.CurrencyA + b.CurrencyB + b.CurrencyC);
            if (boss > 0)
                bosses++;
            if (rewards.Length > 0)
                duties++;
            Check(
                rewards.All(r => r.Item != null)
                    && rewards.Sum(r => r.Amount)
                        == boss
                            + duty.FinalBossCurrencyA
                            + duty.FinalBossCurrencyB
                            + duty.FinalBossCurrencyC,
                $"duty {duty.RowId}"
            );
        }

        int gathered = 0,
            eventItems = 0,
            spear = 0,
            mining = 0,
            unlinked = 0,
            notebooks = 0;
        foreach (var node in tables.GatheringPointBase)
        {
            if (node.GatheringType?.RowId == 0)
                mining++;
            var entries = node.Slots.ToArray();
            foreach (var slot in entries)
            {
                Check(
                    slot.Gathering != null || slot.Spearfishing != null,
                    $"unknown slot {node.RowId}.{slot.Index}"
                );
                if (slot.EventItem != null)
                    eventItems++;
                else if (slot.Item == null)
                    unlinked++;
                else if (slot.Spearfishing != null)
                    spear++;
                else
                    gathered++;
            }
            if (entries.Any(e => e.Spearfishing != null))
                notebooks += node.SpearfishingSpots.Count(n => n.Position != null);
            Check(
                node.MaxStars
                    == entries
                        .Where(e => e.Item != null)
                        .Select(e => (int)e.Stars)
                        .DefaultIfEmpty()
                        .Max(),
                "stars"
            );
        }
        int locations = 0,
            bonuses = 0,
            hidden = 0,
            ephemeral = 0,
            rare = 0;
        foreach (var point in tables.GatheringPoint)
        {
            bonuses += point.Bonuses.Count();
            hidden += point.HiddenItems.Count();
            foreach (var window in point.Windows)
            {
                if (window.Ephemeral)
                    ephemeral++;
                else
                    rare++;
                Check(window.DurationMinutes > 0, $"duration {window.RawDuration}");
                if (window.StartMinute == 1200 && window.Ephemeral)
                    Check(window.DurationMinutes == 240, "midnight");
            }
            foreach (var level in point.Locations)
            {
                Check(level.Object.Link?.RowId == point.RowId, "reverse point lookup");
                if (level.Position != null)
                    locations++;
            }
        }
        Console.WriteLine(
            $"{hidden} additional item links, {ephemeral} ephemeral and {rare} rare windows"
        );
        Check(ephemeral > 0 && rare > 0, "gathering times");
        var fishing = tables.FishingSpot.Sum(f => f.Items.Count());
        var spots = tables.FishingSpot.Count(f => f.Position != null);
        var fish = tables.FishParameter.Count(f => f.Fish != null || f.EventFish != null);
        Console.WriteLine(
            $"{game.DefaultLanguage}: {duties} rewarding duties ({bosses} with mid-boss rewards), "
                + $"{gathered} normal, {eventItems} event, {spear} spear, {unlinked} unresolved slots, {mining} mining, "
                + $"{locations} locations, {bonuses} bonuses, {notebooks} spear maps, {fishing} fishing items, {spots} mapped spots, {fish} fish"
        );
        Check(
            gathered > 0
                && mining > 0
                && spear > 0
                && fishing > 0
                && locations > 0
                && notebooks > 0,
            "empty gathering"
        );
    }
}
