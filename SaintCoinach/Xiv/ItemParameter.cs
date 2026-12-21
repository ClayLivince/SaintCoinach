#nullable enable
using System.Collections.Generic;

namespace SaintCoinach.Xiv;

public sealed record ItemParameter(BaseParam Parameter, double Amount, string? Kind, int? Index)
{
    #region Properties

    public BaseParam BaseParam => Parameter;
    public string? Type => Kind;

    #endregion
}
