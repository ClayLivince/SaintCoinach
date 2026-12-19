#nullable enable
using SaintCoinach.Definitions;

namespace SaintCoinach.Xiv;

public sealed partial class Fate
{
    public byte MaximumClassJobLevel => ClassJobLevelMax;
    public LocalizedText StatusText0 => StatusText[0];
    public LocalizedText StatusText1 => StatusText[1];
    public LocalizedText StatusText2 => StatusText[2];
}
