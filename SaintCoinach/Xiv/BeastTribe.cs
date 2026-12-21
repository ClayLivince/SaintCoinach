#nullable enable
using SaintCoinach.Ex;

namespace SaintCoinach.Xiv;

public sealed partial class BeastTribe
{
    #region Properties

    public LocalizedText RelationName => NameRelation;
    public IconReference? ReputationIcon => IconReputation;

    #endregion
}
