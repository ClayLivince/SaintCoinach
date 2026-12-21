#nullable enable
using System.Collections.Generic;
using System.Linq;

namespace SaintCoinach.Xiv;

public sealed partial class Race
{
    #region Properties

    public IEnumerable<Item> MaleRse => new[] { RSEMBody, RSEMHands, RSEMLegs, RSEMFeet }.OfType<Item>();
    public IEnumerable<Item> FemaleRse => new[] { RSEFBody, RSEFHands, RSEFLegs, RSEFFeet }.OfType<Item>();

    #endregion
}
