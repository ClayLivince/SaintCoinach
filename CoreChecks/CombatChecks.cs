using ARealmReversed = SaintCoinach.ARealmReversed;
using SaintCoinach.Ex;
using SaintCoinach.Xiv;
using Action = SaintCoinach.Xiv.Action;

internal static class CombatChecks
{
    private static void Check(bool ok, string message)
    {
        if (!ok)
            throw new InvalidDataException(message);
    }

    public static void Run(ARealmReversed game)
    {
        var t = game.Tables;
        var categories = t.ClassJobCategory.ToArray();
        var jobs = t.ClassJob.Where(j => game.Rules.Lookup("jobFlags", j.RowId) != null).ToArray();
        Check(
            jobs.Length > 0
                && jobs.All(j =>
                    j.Icon != null
                    && j.FramedIcon != null
                    && categories.Any(c => c.Membership(j.RowId) == true)
                ),
            "job flags"
        );
        Check(
            categories.Any(c => c.Jobs.Count() > 1)
                && categories.All(c => c.Membership(-1) == null),
            "job membership"
        );
        var actions = t.Action.ToArray();
        var mp = actions.Where(a => a.MpCostMode != null).ToArray();
        Check(
            mp.Any(a =>
                a.MpCostMode == "scaled"
                && a.GetMpCost(100) == a.PrimaryCostValue * 100
                && a.GetMpCost(-1) == null
            ) && mp.Any(a => a.MpCostMode == "raw" && a.GetMpCost(100) == a.PrimaryCostValue),
            "MP units"
        );
        Check(
            actions.All(a =>
                a.CastTime.TotalMilliseconds == a.Cast100ms * 100
                && a.RecastTime.TotalMilliseconds == a.Recast100ms * 100
            ),
            "action times"
        );
        Check(
            actions.Any(a => a.Details?.Description.ToString().Length > 0 && a.AssignedJob != null),
            "action description"
        );
        var combo = actions.First(a => a.ActionCombo != null);
        Check(combo.ActionCombo.ComboFollowups.Any(a => a.RowId == combo.RowId), "combo index");
        var owner = actions.First(a => a.ClassJob != null);
        Check(owner.ClassJob.Actions.Any(a => a.RowId == owner.RowId), "job index");
        var statuses = t.Status.ToArray();
        Check(
            statuses.Any(s => s.Kind == "buff")
                && statuses.Any(s => s.Kind == "debuff" && s.CanDispel),
            "status types"
        );
        int Verify(Func<Action, Status> link, Func<Status, IEnumerable<Action>> reverse)
        {
            var expected = actions
                .Select(a => (a.RowId, link(a)?.RowId))
                .Where(p => p.Item2.HasValue)
                .ToHashSet();
            var actual = statuses
                .SelectMany(s => reverse(s).Select(a => (a.RowId, (int?)s.RowId)))
                .ToArray();
            Check(
                expected.Count > 0 && expected.SetEquals(actual),
                $"status index {expected.Count} / {actual.Length}"
            );
            return expected.Count;
        }
        int grants = Verify(a => a.StatusGainSelf, s => s.GrantedBy);
        int costs = Verify(a => a.CostStatus, s => s.ConsumedBy);
        int secondary = Verify(a => a.SecondaryStatus, s => s.SecondaryActions);
        int procs = Verify(a => a.ProcStatus, s => s.ProcActions);
        var duties = t.ContentFinderCondition.Where(c => c.Instance != null).ToArray();
        foreach (var c in duties)
        {
            var duty = c.Instance;
            Check(
                duty.FinderEntries.Any(f => f.RowId == c.RowId)
                    && duty.TimeLimit.TotalMinutes == duty.TimeLimitmin,
                "duty link"
            );
            Check(c.Details?.RowId == c.RowId, "journal details");
            var total = duty
                .FinalBossRewards.Concat(duty.Boss.SelectMany(b => b.TomestoneRewards))
                .Sum(r => r.Amount);
            Check(total == duty.TomestoneRewards.Sum(r => r.Amount), "boss currency");
        }
        Check(duties.Any(c => c.Details.Description.ToString().Length > 0), "duty descriptions");
        Console.WriteLine(
            $"{game.DefaultLanguage}: {jobs.Length} jobs, {actions.Length} actions ({mp.Length} MP), "
                + $"{statuses.Length} statuses, {grants} grants, {costs} costs, {secondary} secondary, {procs} procs, {duties.Length} finder links"
        );
    }
}
