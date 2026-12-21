#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using SaintCoinach.Graphics;
using SaintCoinach.IO;

namespace SaintCoinach.Xiv;

public sealed partial class EquipSlotCategory
{
    #region Fields

    internal static readonly IReadOnlyList<EquipmentSlot> Slots = Array.AsReadOnly(Enum.GetValues<EquipmentSlot>());

    #endregion
    public sbyte SlotValue(EquipmentSlot slot) => slot switch
    {
        EquipmentSlot.MainHand => MainHand,
        EquipmentSlot.OffHand => OffHand,
        EquipmentSlot.Head => Head,
        EquipmentSlot.Body => Body,
        EquipmentSlot.Gloves => Gloves,
        EquipmentSlot.Waist => Waist,
        EquipmentSlot.Legs => Legs,
        EquipmentSlot.Feet => Feet,
        EquipmentSlot.Ears => Ears,
        EquipmentSlot.Neck => Neck,
        EquipmentSlot.Wrists => Wrists,
        EquipmentSlot.FingerL => FingerL,
        EquipmentSlot.FingerR => FingerR,
        EquipmentSlot.SoulCrystal => SoulCrystal,
        _ => throw new ArgumentOutOfRangeException(nameof(slot))
    };
    #region Properties

    public IEnumerable<EquipmentSlot> PossibleSlots => Slots.Where(s => SlotValue(s) > 0);
    public IEnumerable<EquipmentSlot> BlockedSlots => Slots.Where(s => SlotValue(s) < 0);

    #endregion
}
