#nullable enable
using System.Threading;

namespace SaintCoinach.Graphics.Preview;

using SaintCoinach.Graphics.Scene;

public sealed partial class CharacterBuilder
{
    internal string ResidentName(uint id)
    {
        if (
            gameData.CanReadSheet<Xiv.ENpcResident>()
            && gameData.GetSheet<Xiv.ENpcResident>().TryGetRow((int)id, out var row)
        )
            return row.Singular.ToString();
        return "";
    }

    internal (Scene Scene, Motion? Animation, string Pose) Resident(
        uint id,
        CancellationToken token
    )
    {
        var row = gameData.GetSheet<Xiv.ENpcBase>()[checked((int)id)];
        int model = row.ModelCharaId;
        if (model > 0 && tables.ModelChara.TryGetRow(model, out var info) && info.Type != 1)
        {
            if (info.Type != 2 && info.OpenModel() is { } resolved)
            {
                var idle = Motion.TargetIdle(
                    packs,
                    Motion.MonsterSkeleton(info.Model),
                    resolved.File.Path,
                    token,
                    null,
                    resolved.Variant,
                    []
                );
                if (idle != null)
                    return (idle.Scene, idle, "Idle");
            }
            return (Scene.FromCharacter(packs, info, null, token), null, "Model");
        }
        var preset = Import(new NpcChoice((int)id, ""));
        var pose = Pose(preset, 0, WeaponDisplay.Sheathed, token);
        return (pose.Scene, pose.Animation, pose.Label);
    }
}
