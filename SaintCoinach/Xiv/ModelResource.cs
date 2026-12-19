#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using SaintCoinach.Definitions;
using SaintCoinach.Graphics;
using SaintCoinach.IO;

namespace SaintCoinach.Xiv;

public sealed record ModelResource(string ModelPath, string ImcPath, byte Part, int VariantIndex)
{
    internal static int? NextBody(PackCollection packs,XivRules rules,int body) =>
        BoneDeformer.For(packs).Parent(body) ?? (body switch
        {
            1201=>1101,
            1101=>null,
            _=>rules.Id("characterFallbacks",body)
        });

    internal ResolvedModel? Open(PackCollection packs)
    {
        if (!packs.TryGetFile(ModelPath, out var model) || model is not ModelFile file ||
            !packs.TryGetFile(ImcPath, out var imc)) return null;
        var part = new ImcFile(imc).Parts.FirstOrDefault(p => p.Bit == Part);
        if (part == null || (uint)VariantIndex >= part.Variants.Count) return null;
        return new(this, file, part.Variants[VariantIndex]);
    }

    internal static ModelResource? FromKey(XivRules rules, EquipmentSlot slot, Quad key, int? characterType)
    {
        if (key.Value1 <= 0) return null;
        string name = slot.ToString();
        if (rules.Id("slotParts", name) is not int part || (uint)part > byte.MaxValue) return null;
        var kind = rules.Lookup("slotKinds", name);
        if (kind == "weapon")
        {
            var folder = $"chara/weapon/w{key.Value1:D4}/obj/body/b{key.Value2:D4}";
            return new($"{folder}/model/w{key.Value1:D4}b{key.Value2:D4}.mdl",
                $"{folder}/b{key.Value2:D4}.imc", (byte)part, (ushort)key.Value3);
        }

        var body = characterType;
        if (body is not > 0 || kind is not ("equipment" or "accessory") ||
            rules.Lookup("slotSuffixes", name) is not { } suffix) return null;
        string id = $"{kind[0]}{key.Value1:D4}";
        return new($"chara/{kind}/{id}/model/c{body:D4}{id}_{suffix}.mdl",
            $"chara/{kind}/{id}/{id}.imc", (byte)part, (ushort)key.Value2);
    }
}
