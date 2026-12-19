#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using SaintCoinach.Definitions;

namespace SaintCoinach.Xiv;

public sealed partial class Status
{
    public string? Kind => Source.Sheet.Source.Game.Rules.Lookup("statusKinds", StatusCategory);
    public IEnumerable<Action> GrantedBy => Referencing(nameof(Action.StatusGainSelf));
    public IEnumerable<Action> ConsumedBy => Referencing(nameof(Action.PrimaryCostValue))
        .Where(a => a.CostStatus?.RowId == RowId);
    public IEnumerable<Action> SecondaryActions => Referencing(nameof(Action.SecondaryCostValue))
        .Where(a => a.SecondaryStatus?.RowId == RowId);
    public IEnumerable<Action> ProcActions =>
        Source.Sheet.Source.Game.GetSheet("ActionProcStatus", Source.Sheet.Language)
            .LookupAll(RowId, nameof(ActionProcStatus.Status))
            .SelectMany(p => Referencing(nameof(Action.ActionProcStatus), p.RowId));

    private IEnumerable<Action> Referencing(string field, int? key = null) =>
        Source.Sheet.Source.Game.GetSheet("Action", Source.Sheet.Language)
            .LookupAll(key ?? RowId, field).Select(v => new Action(v));

    public byte Category => StatusCategory;
}
