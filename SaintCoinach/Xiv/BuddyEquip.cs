#nullable enable
using SaintCoinach.Ex;

namespace SaintCoinach.Xiv;

public sealed partial class BuddyEquip
{
    #region Properties

    public IconReference? HeadIcon => IconHead;
    public IconReference? BodyIcon => IconBody;
    public IconReference? LegsIcon => IconLegs;

    #endregion
}
