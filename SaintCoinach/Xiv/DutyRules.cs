#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;

namespace SaintCoinach.Xiv;

public sealed partial class ContentFinderConditionRow
{
    public InstanceContentRow? Instance => Content.Link is { Sheet.Name: "InstanceContent" } hit ? new(hit) : null;

    // The duty journal uses the same row ID. The conditional Transient field has a separate meaning.
    public ContentFinderConditionTransientRow? Details =>
        Source.Sheet.Source.Game.Tables.In(Source.Sheet.Language).ContentFinderConditionTransient
            .TryGetRow(RowId, out var row) ? row : null;
}

public sealed partial class InstanceContentRow
{
    public TimeSpan TimeLimit => TimeSpan.FromMinutes(TimeLimitmin);
    public IEnumerable<ContentFinderConditionRow> FinderEntries =>
        Source.Sheet.Source.Game.GetSheet("ContentFinderCondition", Source.Sheet.Language)
            .LookupAll(RowId, nameof(ContentFinderConditionRow.Content))
            .Select(v => new ContentFinderConditionRow(v)).Where(c => c.Instance?.RowId == RowId);

    public IEnumerable<TomestoneReward> FinalBossRewards =>
        Source.Sheet.Source.Game.Tables.In(Source.Sheet.Language).GetTomestones()
            .Rewards(FinalBossCurrencyA, FinalBossCurrencyB, FinalBossCurrencyC);
}

public sealed partial class InstanceContentRow_Boss
{
    public IEnumerable<TomestoneReward> TomestoneRewards =>
        Source.Sheet.Source.Game.Tables.In(Source.Sheet.Language).GetTomestones().Rewards(CurrencyA, CurrencyB, CurrencyC);
}
