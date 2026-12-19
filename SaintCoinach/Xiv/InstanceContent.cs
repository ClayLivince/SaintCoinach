#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using SaintCoinach.Definitions;
using SaintCoinach.Ex;

namespace SaintCoinach.Xiv;

public sealed partial class InstanceContent : IItemSource
{
    public IEnumerable<TomestoneReward> TomestoneRewards
    {
        get
        {
            int a = FinalBossCurrencyA, b = FinalBossCurrencyB, c = FinalBossCurrencyC;
            foreach (var boss in Boss)
            {
                a += boss.CurrencyA;
                b += boss.CurrencyB;
                c += boss.CurrencyC;
            }
            return Source.Sheet.Source.Game.Tables.In(Source.Sheet.Language).GetTomestones().Rewards(a, b, c);
        }
    }

    public TimeSpan TimeLimit => TimeSpan.FromMinutes(TimeLimitmin);
    public IEnumerable<ContentFinderCondition> FinderEntries =>
        Source.Sheet.Source.Game.GetSheet("ContentFinderCondition", Source.Sheet.Language)
            .LookupAll(RowId, nameof(ContentFinderCondition.Content))
            .Select(v => new ContentFinderCondition(v)).Where(c => c.Instance?.RowId == RowId);

    public IEnumerable<TomestoneReward> FinalBossRewards =>
        Source.Sheet.Source.Game.Tables.In(Source.Sheet.Language).GetTomestones()
            .Rewards(FinalBossCurrencyA, FinalBossCurrencyB, FinalBossCurrencyC);
    public IEnumerable<ContentMemberType> PartySetups => FinderEntries.Select(c => c.ContentMemberType)
        .OfType<ContentMemberType>().DistinctBy(m => m.RowId);
    public IEnumerable<TomestoneReward> FixedRewards => TomestoneRewards;
    public IEnumerable<Item> Items => FixedRewards.Select(r => r.Item).OfType<Item>();
    public byte? PartyCount => ContentFinderCondition?.PartyCount;
    public bool? AllowAllianceRegistration => ContentFinderCondition?.AllowAllianceRegistration;
    public LocalizedText? Description => ContentFinderCondition?.Description;
    public IEnumerable<TomestoneReward> NewPlayerTomestones =>
        Source.Sheet.Source.Game.Tables.In(Source.Sheet.Language).GetTomestones()
            .Rewards(NewPlayerBonusA, NewPlayerBonusB, 0);
}
