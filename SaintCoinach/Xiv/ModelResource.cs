#nullable enable
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Runtime.CompilerServices;
using SaintCoinach.Definitions;
using SaintCoinach.Graphics;
using SaintCoinach.Inspection;
using SaintCoinach.IO;

namespace SaintCoinach.Xiv;

public sealed record ModelResource(string ModelPath, string ImcPath, byte Part, int VariantIndex)
{
    #region Fields

    private static readonly ConditionalWeakTable<
        PackCollection,
        ConcurrentDictionary<(int Body, bool Accessory), Lazy<EqdpFile?>>
    > deformerTables = new();

    #endregion

    private static EqdpFile? LoadTable(PackCollection packs, int body, bool accessory)
    {
        string kind = accessory ? "accessory" : "equipment";
        var path = $"chara/xls/charadb/{kind}deformerparameter/c{body:D4}.eqdp";
        try
        {
            return packs.TryGetFile(path, out var file) && file.CommonHeader.Length < (4 << 20)
                ? new EqdpFile(file.GetData())
                : null;
        }
        catch (Exception error)
            when (error is IOException or InvalidDataException or ArgumentException)
        {
            return null;
        }
    }

    private static bool? HasOwnModel(PackCollection packs, int body, EquipmentSlot slot, int set)
    {
        var index = slot switch
        {
            EquipmentSlot.Head or EquipmentSlot.Ears => 0,
            EquipmentSlot.Body or EquipmentSlot.Neck => 1,
            EquipmentSlot.Gloves or EquipmentSlot.Wrists => 2,
            EquipmentSlot.Legs or EquipmentSlot.FingerR => 3,
            EquipmentSlot.Feet or EquipmentSlot.FingerL => 4,
            _ => -1,
        };
        if (index < 0 || set <= 0)
            return null;
        bool accessory =
            slot
            is EquipmentSlot.Ears
                or EquipmentSlot.Neck
                or EquipmentSlot.Wrists
                or EquipmentSlot.FingerR
                or EquipmentSlot.FingerL;
        var table = deformerTables
            .GetOrCreateValue(packs)
            .GetOrAdd(
                (body, accessory),
                key => new(() => LoadTable(packs, key.Body, key.Accessory))
            )
            .Value;
        return table != null && set < table.Count ? table.Slot(set, index).Model : null;
    }

    // EQDP chooses the model owner, PBD supplies the inheritance chain. Partial
    // clients may contain a model but lack its flag. Keep these as a last resort.
    internal static (string Path, int Race, ModelResource? Resource)? ResolveBody(
        PackCollection packs,
        XivRules rules,
        int body,
        EquipmentSlot slot,
        Quad? key
    )
    {
        var visited = new HashSet<int>();
        List<(string Path, int Race, ModelResource? Resource)>? unflagged = null;
        bool weapon = slot is EquipmentSlot.MainHand or EquipmentSlot.OffHand;
        for (
            int race = body;
            (race > 0 || weapon) && visited.Add(race);
            race = NextBody(packs, rules, race) ?? 0
        )
        {
            var resource = key is { } value ? FromKey(rules, slot, value, race) : null;
            if (key != null && resource == null)
                return null;
            string path =
                resource?.ModelPath
                ?? $"chara/equipment/e0000/model/c{race:D4}e0000_{rules.Lookup("slotSuffixes", slot.ToString())}.mdl";
            if (
                !weapon
                && key is { } model
                && HasOwnModel(packs, race, slot, model.Value1) == false
            )
                (unflagged ??= []).Add((path, race, resource));
            else if (packs.FileExists(path))
                return (path, race, resource);
            if (weapon)
                break;
        }
        if (unflagged != null)
            foreach (var candidate in unflagged)
                if (packs.FileExists(candidate.Path))
                    return candidate;
        return null;
    }

    private static int? NextBody(PackCollection packs, XivRules rules, int body) =>
        BoneDeformer.For(packs).Parent(body)
        ?? (
            body switch
            {
                1201 => 1101,
                1101 => null,
                _ => rules.Id("characterFallbacks", body),
            }
        );

    internal ResolvedModel? Open(PackCollection packs)
    {
        if (
            !packs.TryGetFile(ModelPath, out var model)
            || model is not ModelFile file
            || !packs.TryGetFile(ImcPath, out var imc)
        )
            return null;
        var variant = new ImcFile(imc).Entry(Part, VariantIndex);
        return variant is { } entry ? new(this, file, entry) : null;
    }

    internal static ModelResource? FromKey(
        XivRules rules,
        EquipmentSlot slot,
        Quad key,
        int? characterType
    )
    {
        if (key.Value1 <= 0)
            return null;
        string name = slot.ToString();
        if (rules.Id("slotParts", name) is not int part || (uint)part > byte.MaxValue)
            return null;
        var kind = rules.Lookup("slotKinds", name);
        if (kind == "weapon")
        {
            var folder = $"chara/weapon/w{key.Value1:D4}/obj/body/b{key.Value2:D4}";
            return new(
                $"{folder}/model/w{key.Value1:D4}b{key.Value2:D4}.mdl",
                $"{folder}/b{key.Value2:D4}.imc",
                (byte)part,
                (ushort)key.Value3
            );
        }

        var body = characterType;
        if (
            body is not > 0
            || kind is not ("equipment" or "accessory")
            || rules.Lookup("slotSuffixes", name) is not { } suffix
        )
            return null;
        string id = $"{kind[0]}{key.Value1:D4}";
        return new(
            $"chara/{kind}/{id}/model/c{body:D4}{id}_{suffix}.mdl",
            $"chara/{kind}/{id}/{id}.imc",
            (byte)part,
            (ushort)key.Value2
        );
    }
}
