#nullable enable

namespace SaintCoinach.Xiv;

public sealed partial class NpcEquip
{
    public Quad ModelMain => ModelMainHand;
    public Stain? DyeMain => DyeMainHand;
    public Quad ModelSub => ModelOffHand;
    public Stain? DyeOff => DyeOffHand;
}
