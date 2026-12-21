#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using SaintCoinach.Ex;

namespace SaintCoinach.Xiv;

public sealed partial class Action : IClassJobAction
{
    #region Properties

    private SheetCatalog Tables => GameData.Tables;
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

    public string? CostKind => GameData.Rules.Lookup("primaryCostKinds", PrimaryCostType);
    public string? MpCostMode => CostKind is { } kind ? GameData.Rules.Lookup("mpCostModes", kind) : null;
    public Status? CostStatus => CostKind == "StatusAll" && PrimaryCostValue > 0 &&
        Tables.Status.TryGetRow(PrimaryCostValue, out var row) ? row : null;
    public Status? SecondaryStatus => SecondaryCostValue.Link?.AsRow<Status>();
    public Status? ProcStatus => ActionProcStatus?.Status;

    #endregion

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
        GameData.GetSheet<Action>()
            .LookupAll(RowId, nameof(ActionCombo));
    public LocalizedText? Description => Details?.Description;

    public bool CanTargetFriendly => CanTargetAlliance;
    public Action? ComboFrom => ActionCombo;
    public Status? GainedStatus => StatusGainSelf;
    public byte CostType => PrimaryCostType;
    public ushort Cost => PrimaryCostValue;
    public ActionTransient? ActionTransient => Details;

    // Both the reverse monster index and the forward player timeline follow these links.
    internal (int Action, int Cast, int Hit, int CastVfx) TimelineIds(TypedSheet<ActionCastTimeline>? casts)
    {
        ActionCastTimeline? intro = null;
        if (AnimationStartId > 0) casts?.TryGetRow(AnimationStartId, out intro);
        return (AnimationEndId, intro?.NameId ?? 0, ActionTimelineHitId, intro?.VFXId ?? 0);
    }

    public Graphics.Preview.TimelineClip[] ResolveTimeline(
        Func<string,System.Threading.CancellationToken,IEnumerable<string>>? paths = null,
        string? model = null, System.Threading.CancellationToken token = default) =>
        new Graphics.Preview.ActionTimelineResolver(GameData, paths)
            .ResolveAction(RowId, model, token);
}
