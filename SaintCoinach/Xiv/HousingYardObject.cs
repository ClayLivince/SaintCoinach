#nullable enable

namespace SaintCoinach.Xiv;

public sealed partial class HousingYardObject : IHousingItem
{
    #region Properties

    public string ScenePath => $"bgcommon/hou/outdoor/general/{ModelKey:D4}/asset/gar_b0_m{ModelKey:D4}.sgb";

    #endregion
    public Graphics.Sgb.SgbFile? OpenScene() =>
        GameData.Packs.TryGetFile(ScenePath, out var file) ? new(file) : null;
    public override string ToString() => Item?.ToString() ?? base.ToString();

    public bool DestroyedOnRemoval => DestroyOnRemoval;
}
