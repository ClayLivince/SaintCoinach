#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using SaintCoinach.Graphics;
using SaintCoinach.IO;

namespace SaintCoinach.Xiv;

public enum EquipmentSlot
{
    MainHand, OffHand, Head, Body, Gloves, Waist, Legs, Feet, Ears, Neck, Wrists, FingerL, FingerR, SoulCrystal
}

public sealed partial class EquipSlotCategoryRow
{
    private static readonly EquipmentSlot[] Slots = Enum.GetValues<EquipmentSlot>();
    public sbyte SlotValue(EquipmentSlot slot) => Source[slot.ToString()].Read<sbyte>();
    public IEnumerable<EquipmentSlot> PossibleSlots => Slots.Where(s => SlotValue(s) > 0);
    public IEnumerable<EquipmentSlot> BlockedSlots => Slots.Where(s => SlotValue(s) < 0);
}

public sealed record ModelResource(string ModelPath, string ImcPath, byte Part, int VariantIndex)
{
    internal ResolvedModel? Open(PackCollection packs)
    {
        if (!packs.TryGetFile(ModelPath, out var model) || model is not ModelFile file ||
            !packs.TryGetFile(ImcPath, out var imc)) return null;
        var part = new ImcFile(imc).Parts.FirstOrDefault(p => p.Bit == Part);
        if (part == null || (uint)VariantIndex >= part.Variants.Count) return null;
        return new(this, file, part.Variants[VariantIndex]);
    }
}

public sealed record ResolvedModel(ModelResource Resource, ModelFile File, ImcVariant Variant)
{
    public ModelDefinition ReadDefinition() => File.GetModelDefinition();
}

public sealed partial class ModelCharaRow
{
    public ModelResource? Resource
    {
        get
        {
            if (Model == 0 || Source.Sheet.Source.Game.Rules.Lookup("modelBodyKinds", Type) != "monster") return null;
            var folder = $"chara/monster/m{Model:D4}/obj/body/b{Base:D4}";
            return new($"{folder}/model/m{Model:D4}b{Base:D4}.mdl", $"{folder}/b{Base:D4}.imc", 0, Variant);
        }
    }

    public ResolvedModel? OpenModel() => Resource?.Open(Source.Sheet.Source.Excel.PackCollection);
}

public sealed partial class ItemRow
{
    public ModelResource? GetModelResource(EquipmentSlot slot, int? characterType = null, bool secondary = false)
    {
        var key = secondary ? ModelSub : ModelMain;
        if (key.Value1 <= 0 || EquipSlotCategory is not { } category || category.SlotValue(slot) <= 0) return null;
        var rules = Source.Sheet.Source.Game.Rules;
        string name = slot.ToString();
        if (rules.Id("slotParts", name) is not int part || (uint)part > byte.MaxValue) return null;
        var kind = rules.Lookup("slotKinds", name);
        if (kind == "weapon")
        {
            var folder = $"chara/weapon/w{key.Value1:D4}/obj/body/b{key.Value2:D4}";
            return new($"{folder}/model/w{key.Value1:D4}b{key.Value2:D4}.mdl",
                $"{folder}/b{key.Value2:D4}.imc", (byte)part, (ushort)key.Value3);
        }

        var body = characterType ?? ModelCharacterType;
        if (body is not > 0 || kind is not ("equipment" or "accessory") ||
            rules.Lookup("slotSuffixes", name) is not { } suffix) return null;
        string id = $"{kind[0]}{key.Value1:D4}";
        return new($"chara/{kind}/{id}/model/c{body:D4}{id}_{suffix}.mdl",
            $"chara/{kind}/{id}/{id}.imc", (byte)part, (ushort)key.Value2);
    }

    public ResolvedModel? OpenModel(EquipmentSlot slot, int? characterType = null, bool secondary = false)
    {
        var packs = Source.Sheet.Source.Excel.PackCollection;
        int body = characterType ?? ModelCharacterType ?? 0;
        var visited = new HashSet<int>();
        while (visited.Add(body) && GetModelResource(slot, body, secondary) is { } resource)
        {
            if (packs.FileExists(resource.ModelPath)) return resource.Open(packs);
            if (slot is EquipmentSlot.MainHand or EquipmentSlot.OffHand ||
                Source.Sheet.Source.Game.Rules.Id("characterFallbacks", body) is not int next) break;
            body = next;
        }
        return null;
    }
}
