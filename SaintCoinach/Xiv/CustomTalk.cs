#nullable enable
using System.Linq;
using System.Collections.Generic;

namespace SaintCoinach.Xiv;

public sealed partial class CustomTalk
{
    public IEnumerable<ENpcBase> ENpcs =>
        Source.Sheet.Source.Game.Tables.In(Source.Sheet.Language).FindNpcsWithData(RowId);
    public IEnumerable<CustomTalk_Script> ScriptCommands =>
        Script.Where(c => !string.IsNullOrWhiteSpace(c.ScriptInstruction.ToString()));
}
