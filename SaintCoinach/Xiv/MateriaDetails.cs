#nullable enable

namespace SaintCoinach.Xiv;

public sealed record MateriaDetails(Materia Materia, MateriaTier Grade)
{
    #region Properties

    public BaseParam? BaseParam => Materia.BaseParam;
    public int Tier => Grade.Tier;
    public short Value => Grade.Value;

    #endregion
}
