#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using SaintCoinach.Definitions;

namespace SaintCoinach.Xiv;

public sealed partial class ActionRow
{
    private SheetCatalog Tables => Source.Sheet.Source.Game.Tables.In(Source.Sheet.Language);
    public ActionTransientRow? Details => Tables.ActionTransient.TryGetRow(RowId, out var row) ? row : null;
    public TimeSpan CastTime => TimeSpan.FromMilliseconds(Cast100ms * 100);
    public TimeSpan ExtraCastTime => TimeSpan.FromMilliseconds(ExtraCastTime100ms * 100);
    public TimeSpan RecastTime => TimeSpan.FromMilliseconds(Recast100ms * 100);
    public ClassJobRow? AssignedJob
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
    public StatusRow? CostStatus => CostKind == "StatusAll" && PrimaryCostValue > 0 &&
        Tables.Status.TryGetRow(PrimaryCostValue, out var row) ? row : null;
    public StatusRow? SecondaryStatus => SecondaryCostValue.Link is { Sheet.Name: "Status" } hit ? new(hit) : null;
    public StatusRow? ProcStatus => ActionProcStatus?.Status;

    // For all-MP spells this is the minimum required to cast, not the amount actually spent.
    public int? GetMpCost(int level)
    {
        var mode = MpCostMode;
        if (mode == "raw") return PrimaryCostValue;
        if (mode is not ("scaled" or "minimum") || level <= 0 ||
            !Tables.ParamGrow.TryGetRow(level, out var growth) || growth.MpModifier <= 0) return null;
        return checked((int)((long)growth.MpModifier * PrimaryCostValue / 100));
    }

    public IEnumerable<ActionRow> ComboFollowups =>
        Source.Sheet.Source.Game.GetSheet("Action", Source.Sheet.Language)
            .LookupAll(RowId, nameof(ActionCombo)).Select(v => new ActionRow(v));
}

public sealed partial class StatusRow
{
    public string? Kind => Source.Sheet.Source.Game.Rules.Lookup("statusKinds", StatusCategory);
    public IEnumerable<ActionRow> GrantedBy => Referencing(nameof(ActionRow.StatusGainSelf));
    public IEnumerable<ActionRow> ConsumedBy => Referencing(nameof(ActionRow.PrimaryCostValue))
        .Where(a => a.CostStatus?.RowId == RowId);
    public IEnumerable<ActionRow> SecondaryActions => Referencing(nameof(ActionRow.SecondaryCostValue))
        .Where(a => a.SecondaryStatus?.RowId == RowId);
    public IEnumerable<ActionRow> ProcActions =>
        Source.Sheet.Source.Game.GetSheet("ActionProcStatus", Source.Sheet.Language)
            .LookupAll(RowId, nameof(ActionProcStatusRow.Status))
            .SelectMany(p => Referencing(nameof(ActionRow.ActionProcStatus), p.RowId));

    private IEnumerable<ActionRow> Referencing(string field, int? key = null) =>
        Source.Sheet.Source.Game.GetSheet("Action", Source.Sheet.Language)
            .LookupAll(key ?? RowId, field).Select(v => new ActionRow(v));
}
