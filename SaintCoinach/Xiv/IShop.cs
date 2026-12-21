#nullable enable
using System.Collections.Generic;
using SaintCoinach.Ex;

namespace SaintCoinach.Xiv;

public interface IShop : IItemSource, ILocatable
{
    #region Properties

    IEnumerable<ENpcBase> Vendors { get; }
    IEnumerable<ShopExchange> Exchanges { get; }
    LocalizedText? Name { get; }

    #endregion
}
