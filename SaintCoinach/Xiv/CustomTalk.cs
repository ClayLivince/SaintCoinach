#nullable enable
using System.Linq;
using System.Collections.Generic;

namespace SaintCoinach.Xiv;

public sealed partial class CustomTalk
{
    #region Properties

    public IEnumerable<ENpcBase> ENpcs =>
        GameData.Tables.FindNpcsWithData(RowId);
    public IEnumerable<CustomTalk_Script> ScriptCommands =>
        Script.Where(c => !string.IsNullOrWhiteSpace(c.ScriptInstruction.ToString()));

    #endregion
}
