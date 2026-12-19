#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using SaintCoinach.Definitions;

namespace SaintCoinach.Xiv;

public sealed partial class Action : IClassJobAction
{
    private SheetCatalog Tables => Source.Sheet.Source.Game.Tables.In(Source.Sheet.Language);
    public ActionTransient? Details => Tables.ActionTransient.TryGetRow(RowId, out var row) ? row : null;
    public TimeSpan CastTime => TimeSpan.FromMilliseconds(Cast100ms * 100);
    public TimeSpan ExtraCastTime => TimeSpan.FromMilliseconds(ExtraCastTime100ms * 100);
    public TimeSpan RecastTime => TimeSpan.FromMilliseconds(Recast100ms * 100);
    public ClassJob? AssignedJob
    {
        get
        {
            if (ClassJob is { } job) return job;
            var candidates = ClassJobCategory?.Jobs.Take(2).ToArray();
            return candidates is [var only] ? only : null;
        }
    }

    public string? CostKind => Source.Sheet.Source.Game.Rules.Lookup("primaryCostKinds", PrimaryCostType);
    public string? MpCostMode => CostKind is { } kind ? Source.Sheet.Source.Game.Rules.Lookup("mpCostModes", kind) : null;
    public Status? CostStatus => CostKind == "StatusAll" && PrimaryCostValue > 0 &&
        Tables.Status.TryGetRow(PrimaryCostValue, out var row) ? row : null;
    public Status? SecondaryStatus => SecondaryCostValue.Link is { Sheet.Name: "Status" } hit ? new(hit) : null;
    public Status? ProcStatus => ActionProcStatus?.Status;

    // For all-MP spells this is the minimum required to cast, not the amount actually spent.
    public int? GetMpCost(int level)
    {
        var mode = MpCostMode;
        if (mode == "raw") return PrimaryCostValue;
        if (mode is not ("scaled" or "minimum") || level <= 0 ||
            !Tables.ParamGrow.TryGetRow(level, out var growth) || growth.MpModifier <= 0) return null;
        return checked((int)((long)growth.MpModifier * PrimaryCostValue / 100));
    }

    public IEnumerable<Action> ComboFollowups =>
        Source.Sheet.Source.Game.GetSheet("Action", Source.Sheet.Language)
            .LookupAll(RowId, nameof(ActionCombo)).Select(v => new Action(v));
    public LocalizedText? Description => Details?.Description;

    public bool CanTargetFriendly => CanTargetAlliance;
    public Action? ComboFrom => ActionCombo;
    public Status? GainedStatus => StatusGainSelf;
    public byte CostType => PrimaryCostType;
    public ushort Cost => PrimaryCostValue;
    public ActionTransient? ActionTransient => Details;

    // Both the reverse monster index and the forward player timeline follow these links.
    internal static (int Action, int Cast, int Hit, int CastId) TimelineIds(Func<string,int> field, Func<int,int> castTimeline)
    {
        int cast = field("AnimationStart");
        return (field("AnimationEnd"), cast > 0 ? castTimeline(cast) : 0, field("ActionTimelineHit"), cast);
    }

    public Graphics.Preview.TimelineClip[] ResolveTimeline(
        Func<string,System.Threading.CancellationToken,IEnumerable<string>>? paths = null,
        string? model = null, System.Threading.CancellationToken token = default) =>
        new Graphics.Preview.ActionTimelineResolver(Source.Sheet.Source.Game, Source.Sheet.Language, paths)
            .ResolveAction(RowId, model, token);
}
