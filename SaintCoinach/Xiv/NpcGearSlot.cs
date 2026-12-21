#nullable enable
using SaintCoinach.Ex;

namespace SaintCoinach.Xiv;

internal readonly record struct NpcGearSlot(long Model, int Dye, int SecondaryDye)
{
    internal NpcGearSlot(Byte4 model, int dye, int secondaryDye)
        : this(
            model.A | (long)model.B << 8 | (long)model.C << 16 | (long)model.D << 24,
            dye,
            secondaryDye
        ) { }
}

public sealed partial class ENpcBase
{
    internal NpcGearSlot Gear(EquipmentSlot slot) =>
        slot switch
        {
            EquipmentSlot.Head => new(ModelHead, DyeHeadId, Dye2HeadId),
            EquipmentSlot.Body => new(ModelBody, DyeBodyId, Dye2BodyId),
            EquipmentSlot.Gloves => new(ModelHands, DyeHandsId, Dye2HandsId),
            EquipmentSlot.Legs => new(ModelLegs, DyeLegsId, Dye2LegsId),
            EquipmentSlot.Feet => new(ModelFeet, DyeFeetId, Dye2FeetId),
            EquipmentSlot.Ears => new(ModelEars, DyeEarsId, Dye2EarsId),
            EquipmentSlot.Neck => new(ModelNeck, DyeNeckId, Dye2NeckId),
            EquipmentSlot.Wrists => new(ModelWrists, DyeWristsId, Dye2WristsId),
            EquipmentSlot.FingerL => new(ModelLeftRing, DyeLeftRingId, Dye2LeftRingId),
            EquipmentSlot.FingerR => new(ModelRightRing, DyeRightRingId, Dye2RightRingId),
            EquipmentSlot.MainHand => new(ModelMainHand.ToInt64(), DyeMainHandId, Dye2MainHandId),
            EquipmentSlot.OffHand => new(ModelOffHand.ToInt64(), DyeOffHandId, Dye2OffHandId),
            _ => default,
        };
}

public sealed partial class NpcEquip
{
    internal NpcGearSlot Gear(EquipmentSlot slot) =>
        slot switch
        {
            EquipmentSlot.Head => new(ModelHead, DyeHeadId, Dye2HeadId),
            EquipmentSlot.Body => new(ModelBody, DyeBodyId, Dye2BodyId),
            EquipmentSlot.Gloves => new(ModelHands, DyeHandsId, Dye2HandsId),
            EquipmentSlot.Legs => new(ModelLegs, DyeLegsId, Dye2LegsId),
            EquipmentSlot.Feet => new(ModelFeet, DyeFeetId, Dye2FeetId),
            EquipmentSlot.Ears => new(ModelEars, DyeEarsId, Dye2EarsId),
            EquipmentSlot.Neck => new(ModelNeck, DyeNeckId, Dye2NeckId),
            EquipmentSlot.Wrists => new(ModelWrists, DyeWristsId, Dye2WristsId),
            EquipmentSlot.FingerL => new(ModelLeftRing, DyeLeftRingId, Dye2LeftRingId),
            EquipmentSlot.FingerR => new(ModelRightRing, DyeRightRingId, Dye2RightRingId),
            EquipmentSlot.MainHand => new(ModelMainHand.ToInt64(), DyeMainHandId, Dye2MainHandId),
            EquipmentSlot.OffHand => new(ModelOffHand.ToInt64(), DyeOffHandId, Dye2OffHandId),
            _ => default,
        };
}
