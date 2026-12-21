#nullable enable

namespace SaintCoinach.Xiv;

public sealed partial class Emote
{
    #region Properties

    public LogMessage? TargetedLogMessage => LogMessageTargeted;
    public LogMessage? UntargetedLogMessage => LogMessageUntargeted;

    #endregion
}
