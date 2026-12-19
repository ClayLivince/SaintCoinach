#nullable enable
using System.Collections.Generic;
using SaintCoinach.Definitions;

namespace SaintCoinach.Xiv;

public interface IShop : IItemSource, ILocatable
{
    IEnumerable<ENpcBase> Vendors { get; }
    IEnumerable<ShopExchange> Exchanges { get; }
    LocalizedText? Name { get; }
}
