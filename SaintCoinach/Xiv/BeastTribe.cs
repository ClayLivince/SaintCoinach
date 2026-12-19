#nullable enable
using SaintCoinach.Definitions;

namespace SaintCoinach.Xiv;

public sealed partial class BeastTribe
{
    public LocalizedText RelationName => NameRelation;
    public IconReference? ReputationIcon => IconReputation;
}
