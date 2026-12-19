#nullable enable

namespace SaintCoinach.Xiv;

public sealed partial class Emote
{
    public LogMessage? TargetedLogMessage => LogMessageTargeted;
    public LogMessage? UntargetedLogMessage => LogMessageUntargeted;
}
