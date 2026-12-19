#nullable enable
using System.Collections.Generic;
using System.Linq;
using SaintCoinach.Definitions;

namespace SaintCoinach.Xiv;

public sealed partial class GrandCompany
{
    public Item? SealItem => Source.Sheet.Source.Game.Rules.Id("companySeals", RowId) is int id &&
        Source.Sheet.Source.Game.Tables.In(Source.Sheet.Language).Item.TryGetRow(id, out var item) ? item : null;

    public LocalizedText Name => Singular;
}
