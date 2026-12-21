#nullable enable
using System.Linq;
using System.Collections.Generic;

namespace SaintCoinach.Xiv;

public sealed partial class RelicNote
{
    #region Properties

    public IEnumerable<RelicNote_Monsters> Targets => Monsters.Where(m => m.Count > 0 && m.NoteTargetCommon != null);
    public IEnumerable<MonsterNoteTarget> NotoriousTargets => MonsterNoteTargetNM.OfType<MonsterNoteTarget>();
    public IEnumerable<Leve> Leves => Leve.OfType<Leve>();

    #endregion
}
