#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using SaintCoinach.Graphics;
using SaintCoinach.IO;

namespace SaintCoinach.Xiv;

public sealed partial class EquipSlotCategory
{
    internal static readonly IReadOnlyList<EquipmentSlot> Slots = Array.AsReadOnly(Enum.GetValues<EquipmentSlot>());
    public sbyte SlotValue(EquipmentSlot slot) => Source[slot.ToString()].Read<sbyte>();
    public IEnumerable<EquipmentSlot> PossibleSlots => Slots.Where(s => SlotValue(s) > 0);
    public IEnumerable<EquipmentSlot> BlockedSlots => Slots.Where(s => SlotValue(s) < 0);
}
