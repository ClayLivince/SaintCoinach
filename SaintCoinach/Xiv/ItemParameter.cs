#nullable enable
using System.Collections.Generic;
using SaintCoinach.Definitions;

namespace SaintCoinach.Xiv;

public sealed record ItemParameter(BaseParam Parameter, double Amount, string? Kind, int? Index)
{
    public BaseParam BaseParam => Parameter;
    public string? Type => Kind;
}
