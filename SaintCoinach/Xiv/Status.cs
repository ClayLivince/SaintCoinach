#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;

namespace SaintCoinach.Xiv;

public sealed partial class Status
{
    #region Properties

    public string? Kind => GameData.Rules.Lookup("statusKinds", StatusCategory);
    public IEnumerable<Action> GrantedBy => Referencing(nameof(Action.StatusGainSelf));
    public IEnumerable<Action> ConsumedBy => Referencing(nameof(Action.PrimaryCostValue))
        .Where(a => a.CostStatus?.RowId == RowId);
    public IEnumerable<Action> SecondaryActions => Referencing(nameof(Action.SecondaryCostValue))
        .Where(a => a.SecondaryStatus?.RowId == RowId);
    public IEnumerable<Action> ProcActions =>
        GameData.GetSheet<ActionProcStatus>()
            .LookupAll(RowId, nameof(ActionProcStatus.Status))
            .SelectMany(p => Referencing(nameof(Action.ActionProcStatus), p.RowId));

    #endregion

    private IEnumerable<Action> Referencing(string field, int? key = null) =>
        GameData.GetSheet<Action>()
            .LookupAll(key ?? RowId, field);

    public byte Category => StatusCategory;
}
