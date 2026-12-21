using SaintCoinach.Ex;
using ARealmReversed = SaintCoinach.ARealmReversed;
using SaintCoinach.Xiv;

internal static class ActivityChecks
{
    private static void Check(bool ok, string message)
    {
        if (!ok)
            throw new InvalidDataException(message);
    }

    public static void Run(ARealmReversed game)
    {
        var t = game.Tables;
        var sequences = t.CompanyCraftSequence.Where(s => s.ResultItem != null).ToArray();
        var unlocked = t
            .CompanyCraftDraft.SelectMany(d => d.UnlockedSequences.Select(s => (d.RowId, s.RowId)))
            .ToArray();
        var forward = sequences
            .Where(s => Convert.ToInt32(s.Source["CompanyCraftDraft"].Raw) >= 0)
            .Select(s => (s.CompanyCraftDraft!.RowId, s.RowId))
            .ToArray();
        Check(
            unlocked.Length == forward.Length
                && unlocked.ToHashSet().SetEquals(forward)
                && unlocked.Any(pair => pair.Item1 == 0),
            "workshop draft zero and reverse lookup"
        );
        var airships = sequences.Count(s => s.AirshipPart != null);
        var submarines = sequences.Count(s => s.SubmarinePart != null);
        Console.WriteLine($"{airships} airship parts, {submarines} submarine parts");
        Check(
            airships > 0
                && submarines > 0
                && sequences.All(s => s.CompanyCraftDraftCategory != null)
                && t.CompanyCraftDraft.Any(d => d.CompanyCraftDraftCategory?.RowId == 0),
            "workshop categories"
        );
        var supplies = sequences.SelectMany(s => s.Ingredients).ToArray();
        Check(sequences.All(s => s.Ingredients.Any()), "empty company recipe");
        Check(
            supplies.Any(r => r.Phase > 1)
                && supplies.All(r =>
                    r.Request.TotalQuantity == (long)r.Request.SetQuantity * r.Request.SetsRequired
                ),
            "workshop quantities"
        );
        Check(t.CompanyCraftDraft.Any(d => d.Materials.Any()), "draft materials");
        Console.WriteLine(
            $"{game.DefaultLanguage}: {sequences.Length} workshop recipes, {unlocked.Length} unlocks, {supplies.Length} supplies"
        );

        var leves = t.Leve.Where(l => l.LeveAssignmentType != null).ToArray();
        var turnIns = t.CraftLeve.Where(c => c.Leve != null).ToArray();
        foreach (var craft in turnIns)
            Check(craft.Leve.Delivery?.RowId == craft.RowId, $"craft delivery {craft.RowId}");
        var groups = t.LeveRewardItem.SelectMany(r => r.Groups).ToArray();
        foreach (var group in groups)
        {
            var entries = group.Items.ToArray();
            Check(group.Probability is > 0 and <= 1, "leve probability");
            if (entries.Length > 0)
                Check(
                    Math.Abs(
                        group.EstimatedItemProbability.Value * entries.Length - group.Probability
                    ) < 1e-10,
                    "leve split"
                );
        }
        var companies = leves.Where(l => l.Company != null).ToArray();
        Check(
            companies.Select(l => l.Company.RowId).Distinct().Count() == 3,
            "company assignments"
        );
        Check(
            leves.Any(l => l.ExpReward == 0 && l.EstimatedExperience > 0)
                && leves.Any(l => l.PlateIcon != null && l.FrameIcon != null && l.Locations.Any()),
            "leve links"
        );
        Console.WriteLine(
            $"{leves.Length} leves, {companies.Length} company, {turnIns.Length} deliveries, "
                + $"{turnIns.Sum(c => c.Deliveries.Count())} requests, {groups.Length} reward groups, {groups.Sum(g => g.Items.Count())} choices"
        );

        int random = 0,
            normal = 0,
            zero = 0;
        foreach (
            var venture in t.RetainerTask.Where(v =>
                v.ClassJobCategory != null && Convert.ToInt32(v.Task.Raw) != 0
            )
        )
        {
            var tiers = venture.Tiers.ToArray();
            Check(
                tiers.All(r => r.Minimum.HasValue && r.Stat.HasValue)
                    && venture.BaseDuration.TotalMinutes == venture.MaxTimemin,
                $"venture threshold {venture.RowId}"
            );
            if (venture.IsRandom)
            {
                Check(
                    venture.Random != null
                        && venture.Normal == null
                        && tiers is [{ Quantity: null }],
                    "random venture"
                );
                random++;
            }
            else
            {
                Check(
                    venture.Normal?.Item != null
                        && venture.Random == null
                        && tiers
                            .Select(r => r.Quantity.Value)
                            .SequenceEqual(venture.Normal.Quantity),
                    $"venture yield {venture.RowId}"
                );
                if (venture.RetainerTaskParameter.RowId == 0)
                {
                    Check(tiers.Skip(1).Any(r => r.Minimum > 0), "venture parameter zero");
                    zero++;
                }
                normal++;
            }
        }
        Check(normal > 0 && random > 0 && zero > 0, "venture coverage");
        var grades = t.Materia.SelectMany(m => m.Grades).ToArray();
        foreach (var m in t.Materia)
        {
            Check(m.Grades.Count() == m.Item.Count(i => i != null), "materia slots");
            foreach (var g in m.Grades)
                Check(
                    g.Item.RowId == m.Item[g.Tier].RowId
                        && g.Value == m.Value[g.Tier]
                        && g.Grade == g.Tier + 1,
                    "materia pair"
                );
        }
        var companions = t.Companion.Where(c => c.HP > 0).ToArray();
        Check(
            grades.Length > 0
                && companions.Length > 0
                && companions.All(c =>
                    c.Details?.RowId == c.RowId
                    && c.Details.Source.Sheet.Language == game.DefaultLanguage
                ),
            "companion join"
        );
        Check(
            companions.Any(c =>
                c.Details.HasAreaAttack
                && c.Details.Attack > 0
                && c.Details.Defense > 0
                && c.Details.Speed > 0
                && c.Details.MinionSkillType != null
            ),
            "minion stats"
        );
        Console.WriteLine(
            $"{normal} normal ventures ({zero} zero parameter), {random} random, {grades.Length} materia, {companions.Length} minions with HP"
        );
    }
}
