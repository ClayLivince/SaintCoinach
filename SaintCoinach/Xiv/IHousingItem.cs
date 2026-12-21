#nullable enable

namespace SaintCoinach.Xiv;

public interface IHousingItem
{
    #region Properties

    int RowId { get; }
    ushort ModelKey { get; }
    byte HousingItemCategory { get; }
    byte PlaceLimitType { get; }
    Item? Item { get; }
    bool DestroyOnRemoval { get; }
    string ScenePath { get; }

    #endregion
    Graphics.Sgb.SgbFile? OpenScene();
}
