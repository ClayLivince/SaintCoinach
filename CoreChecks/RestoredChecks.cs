using SaintCoinach.Ex;
using ARealmReversed = SaintCoinach.ARealmReversed;
using SaintCoinach.Xiv;

internal static class RestoredChecks
{
    private static void Check(bool ok, string message)
    {
        if (!ok)
            throw new InvalidDataException(message);
    }

    internal static void Run(ARealmReversed game)
    {
        var t = game.Tables;
        CheckInitializers(t);
        var point = t.GatheringPoint.First(p => p.GatheringPointBase?.GatheringType != null);
        Check(
            point.Base?.RowId == point.GatheringPointBase!.RowId
                && point.Base?.Type?.RowId == point.GatheringPointBase.GatheringType!.RowId,
            "gathering aliases"
        );
        var book = t.GatheringSubCategory.First(c => c.FolkloreBook.ToString().Length > 0);
        Check(book.FolkloreBookName == book.FolkloreBook.ToString(), "folklore alias");
        var recipe = t.Recipe.First(r =>
            r.ItemResult != null && r.Materials.Any(m => !m.IsCrystal)
        );
        var result = recipe.ItemResult!;
        Check(
            recipe.ResultItem?.RowId == result.RowId
                && recipe.ResultCount == recipe.AmountResult
                && result.Ask == result.PriceMid
                && result.Bid == result.PriceLow,
            "item and recipe aliases"
        );
        var material = recipe.Materials.First(m => !m.IsCrystal).Item;
        Check(result.RecipesAsResult.Any(r => r.RowId == recipe.RowId), "recipe result");
        Check(
            material.RecipesAsMaterial.Count(r => r.RowId == recipe.RowId) == 1,
            "recipe ingredient"
        );
        Check(
            recipe
                .Materials.Where(m => m.IsCrystal)
                .All(m => !m.Item.RecipesAsMaterial.Any(r => r.RowId == recipe.RowId)),
            "crystal exclusion"
        );
        Check(
            t.FindItem(result.RowId) is Item
                && t.FindAction(t.CraftAction.First(r => r.RowId > 0).RowId) is CraftAction,
            "combined collections"
        );
        Check(
            ItemComparer.Default.Compare(result, material)
                == -ItemComparer.Default.Compare(material, result),
            "item sort"
        );
        var special = t.EventItem.First(i => i.RowId > 0);
        Check(
            t.FindItem(special.RowId) is EventItem
                && t.FindItem(special.RowId)?.StackSize == special.StackSize,
            "event item lookup"
        );
        Check(
            t.GCShop.All(s =>
                s.Offers.All(o =>
                    o.Cost.Item?.RowId == s.GrandCompany?.SealItem?.RowId
                    && o.Cost.Count == o.GCSealsCost
                )
            ),
            "GC cost alias"
        );
        var offers = t.GetShopExchanges()
            .Where(e => e.Rewards.Any(r => r.Item != null) && e.Costs.Any(c => c.Item != null))
            .GroupBy(e => e.Shop.GetType())
            .Select(g => g.First())
            .ToArray();
        Check(offers.Length == 5, "five shop types");
        foreach (var offer in offers)
        {
            var reward = offer.Rewards.First(r => r.Item != null).Item!;
            var cost = offer.Costs.First(r => r.Item != null).Item!;
            var match = reward.AsShopItems.First(e =>
                e.Shop.GetType() == offer.Shop.GetType()
                && e.Shop.RowId == offer.Shop.RowId
                && e.Listing.RowId == offer.Listing.RowId
                && e.Listing.SubId == offer.Listing.SubId
                && e.Listing.Source.Path == offer.Listing.Source.Path
            );
            Check(cost.AsShopPayment.Contains(match), "shop reverse index");
            Check(
                reward.Sources.Any(s =>
                    s.GetType() == match.Shop.GetType() && s.RowId == match.Shop.RowId
                ),
                "shop source"
            );
        }
        Check(
            t.GetHousingItems()
                .Where(h => h.Item != null)
                .Select(h => h.GetType())
                .Distinct()
                .Count() == 2,
            "indoor and outdoor furnishing"
        );
        Check(
            t.FishingSpot.Any(s =>
                s.Locations.Any(l => l.PlaceName != null && l.Position == s.Position)
            ),
            "fishing place"
        );
        Check(!t.RetainerTaskRandom.Any(r => r.Items.Any()), "random ventures have no fixed item");
        var q = t.Quest.First(q => q.Items.Any() && q.InvolvedENpcs.Any());
        Check(q.Items.First().Sources.OfType<Quest>().Any(s => s.RowId == q.RowId), "quest source");
        var icons = t
            .CharaMakeType.First(c => c.FacialFeatureIcons.Any())
            .FacialFeatureIcons.ToArray();
        Check(icons.Select(i => i.Index).Distinct().Count() == icons.Length, "facial icon slots");
        Check(
            t.TerritoryType.Where(v => v.WeatherRate != null)
                .All(v => v.EffectiveWeatherRate?.RowId == v.WeatherRate?.RowId),
            "direct weather rate precedence"
        );
        Check(t.RacingChocoboName.Any(n => n.Info != null), "chocobo name");
        Check(t.AetherCurrent.Any(c => c.Locations.Any()), "aether current locations");
        Check(t.CustomTalk.Any(c => c.ENpcs.Any() && c.ScriptCommands.Any()), "talk links");
        Check(t.RelicNote.Any(r => r.Targets.Any()), "relic targets");
        Check(t.TripleTriadCard.Any(c => c.Top > 0 && c.Bottom > 0), "card stats");
        Check(t.Mount.Any(m => m.Description?.ToString().Length > 0), "mount transient");
        Check(
            WeatherRate.CalculateTarget(0) == 56
                && WeatherRate.CalculateTarget(1399) == 56
                && WeatherRate.CalculateTarget(1400) == 12
                && WeatherRate.CalculateTarget(2800) == 0,
            "weather cycle"
        );
        var rate = t.WeatherRate.First(w => w.PossibleWeathers.Count() > 1);
        Check(
            rate.PossibleWeathers.Any(w =>
                w.RowId == rate.Forecast(DateTimeOffset.UnixEpoch)?.RowId
            ),
            "weather forecast"
        );
        Console.WriteLine($"{game.DefaultLanguage}: restored XIV relations passed");
    }

    private static void CheckInitializers(SheetCatalog t)
    {
        var slots = t.GetEquipmentSlots();
        foreach (var category in t.EquipSlotCategory)
        {
            Check(
                category.PossibleSlots.SequenceEqual(slots.Where(s => category.SlotValue(s) > 0)),
                "possible slots"
            );
            Check(
                category.BlockedSlots.SequenceEqual(slots.Where(s => category.SlotValue(s) < 0)),
                "blocked slots"
            );
        }
        var grades = t
            .Materia.SelectMany(m => m.Grades.Select(g => (Materia: m, Grade: g)))
            .DistinctBy(v => v.Grade.Item.RowId)
            .ToArray();
        Check(grades.Length > 0, "materia grades");
        foreach (var (materia, grade) in grades)
        {
            var item = grade.Item;
            Check(
                item.Tier == grade.Tier
                    && item.Value == grade.Value
                    && item.BaseParam?.RowId == materia.BaseParam?.RowId,
                "materia item lookup"
            );
        }
        var gear = t.Item.First(i => i.GetModelResource(EquipmentSlot.MainHand) != null);
        Check(
            t.GetModelResource(EquipmentSlot.MainHand, gear.ModelMain)
                == gear.GetModelResource(EquipmentSlot.MainHand),
            "model from raw key"
        );
        int groups = 0;
        foreach (var quest in t.Quest)
        {
            var requirements = quest.Requirements;
            Check(
                ReferenceEquals(requirements.Quest, quest)
                    && requirements
                        .PreviousQuest.Quests.Select(q => q.RowId)
                        .SequenceEqual(quest.PreviousQuests.Select(q => q.RowId))
                    && requirements
                        .InstanceContent.InstanceContents.Select(d => d.RowId)
                        .SequenceEqual(quest.RequiredDuties.Select(d => d.RowId)),
                "quest prerequisites"
            );
            var rewards = quest.RewardDetails;
            var grouped = rewards.Items.ToArray();
            groups += grouped.Length;
            Check(
                ReferenceEquals(rewards.Quest, quest)
                    && grouped.Sum(g => g.Items.Count) == quest.ItemRewards.Count(),
                "quest payout count"
            );
            foreach (var group in grouped)
            {
                var first = group.Items.First();
                foreach (var r in group.Items)
                {
                    Check(
                        r.Mode == group.Type
                            && r.Category?.RowId == group.ClassJobCategory?.RowId
                            && r.IsOptional == first.IsOptional
                            && r.JobSubId == first.JobSubId,
                        "reward group"
                    );
                    Check(
                        r.AmountsByRank == null
                            ? r.Counts.Count == 1 && r.Counts[0] == r.Amount
                            : r.Counts.SequenceEqual(r.AmountsByRank.Select(v => (uint)v)),
                        "reward counts"
                    );
                }
            }
        }
        Check(groups > 0, "missing quest groups");
        var recipe = t.Recipe.First(r => r.RecipeLevelTable != null);
        Check(
            recipe.RecipeLevel?.RecipeLevelTable?.RowId == recipe.RecipeLevelTable?.RowId,
            "recipe level source"
        );
        Check(
            t.GilShop.SelectMany(s => s.Offers)
                .All(o => o.Cost?.Count == o.Price && o.Cost?.Item != null),
            "gil cost"
        );
        Check(
            t.DisposalShop.SelectMany(s => s.Offers)
                .All(o => o.Cost.Count == 1 && o.Cost.IsHq == o.DisposedHQ),
            "disposal cost"
        );
        Console.WriteLine($"{groups} quest reward groups checked");
    }
}
