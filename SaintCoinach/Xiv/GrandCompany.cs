#nullable enable
using System.Collections.Generic;
using System.Linq;
using SaintCoinach.Ex;

namespace SaintCoinach.Xiv;

public sealed partial class GrandCompany
{
    #region Properties

    public Item? SealItem => GameData.Rules.Id("companySeals", RowId) is int id &&
        GameData.Tables.Item.TryGetRow(id, out var item) ? item : null;

    public LocalizedText Name => Singular;

    #endregion
}
