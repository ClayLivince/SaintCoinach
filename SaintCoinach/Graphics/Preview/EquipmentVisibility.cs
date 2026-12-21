#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using SaintCoinach.Inspection;
using static SaintCoinach.Inspection.EquipmentFlags;
using Slot = SaintCoinach.Xiv.EquipmentSlot;

namespace SaintCoinach.Graphics.Preview;

public sealed partial class CharacterBuilder
{
    #region Fields

    static readonly ConditionalWeakTable<IO.PackCollection, Lazy<EquipmentFile?>> equipmentFlags =
        new();

    static readonly ConditionalWeakTable<IO.PackCollection, Lazy<EquipmentFile?>> gimmicks = new();

    #endregion

    public Gimmick Visor(Garment? head)
    {
        int set = (int)((head?.Model ?? 0) & 65535);
        if (set == 0)
            return default;
        return gimmicks
                .GetValue(
                    packs,
                    p => new Lazy<EquipmentFile?>(() =>
                    {
                        try
                        {
                            if (
                                p.TryGetFile(
                                    "chara/xls/equipmentparameter/gimmickparameter.gmp",
                                    out var file
                                )
                            )
                                return new EquipmentFile(file.GetData());
                        }
                        catch (Exception e)
                            when (e is System.IO.IOException or System.IO.InvalidDataException) { }
                        return null;
                    })
                )
                .Value?.Gimmick(set)
            ?? default;
    }

    // Only resolved pieces may hide geometry. Set zero is the EQP control word.
    (HashSet<Slot> Slots, HashSet<string> Seams, bool Hair, bool Tail) Coverage(
        CharacterPreset c,
        int body
    )
    {
        var slots = new HashSet<Slot>();
        var seams = new HashSet<string>(StringComparer.Ordinal);
        var table = equipmentFlags
            .GetValue(
                packs,
                p => new Lazy<EquipmentFile?>(() =>
                {
                    try
                    {
                        if (
                            p.TryGetFile(
                                "chara/xls/equipmentparameter/equipmentparameter.eqp",
                                out var file
                            )
                        )
                            return new EquipmentFile(file.GetData());
                    }
                    catch (Exception e)
                        when (e is System.IO.IOException or System.IO.InvalidDataException) { }
                    return null;
                })
            )
            .Value;
        if (table == null)
            return (slots, seams, false, false);
        EquipmentFlags Flags(Slot slot, EquipmentFlags enabled)
        {
            if (
                slots.Contains(slot)
                || !c.Equipment.TryGetValue(slot, out var gear)
                || c.Equipment.Values.Any(g => g.Blocked.Contains(slot))
            )
                return 0;
            int set = (int)(gear.Model & 65535);
            if (set == 0 || FindModel(body, slot, gear.Model) == null)
                return 0;
            var flags = table.Flags(set);
            return flags.HasFlag(enabled) ? flags : 0;
        }
        void Require(EquipmentFlags flags, Slot slot, EquipmentFlags show)
        {
            if (flags != 0 && !flags.HasFlag(show))
                slots.Add(slot);
        }
        var coat = Flags(Slot.Body, BodyEnabled);
        Require(coat, Slot.Legs, BodyShowLegs);
        Require(coat, Slot.Gloves, BodyShowHands);
        Require(coat, Slot.Head, BodyShowHead);
        Require(coat, Slot.Neck, BodyShowNecklace);
        Require(coat, Slot.Wrists, BodyShowBracelets);
        var legs = Flags(Slot.Legs, LegsEnabled);
        Require(legs, Slot.Feet, LegsShowFeet);
        var boots = Flags(Slot.Feet, FeetEnabled);
        var hands = Flags(Slot.Gloves, HandsEnabled);
        Require(hands, Slot.Wrists, HandsShowBracelets);
        Require(hands, Slot.FingerL, HandsShowRingLeft);
        Require(hands, Slot.FingerR, HandsShowRingRight);
        var head = Flags(Slot.Head, HeadEnabled);
        Require(head, Slot.Neck, HeadShowNecklace);
        Require(
            head,
            Slot.Ears,
            c.Race switch
            {
                2 or 3 => HeadShowEarringsElezenLalafell,
                4 or 7 or 8 => HeadShowEarringsMiqoteHrothgarViera,
                6 => HeadShowEarringsAuRa,
                _ => HeadShowEarringsHyurRoegadyn,
            }
        );
        if ((coat & (BodyHideWaist | BodyHideThighs)) != 0)
            seams.Add("atr_kod");
        if (
            coat.HasFlag(BodyHideThighs) && !coat.HasFlag(BodyHideWaist)
            || legs.HasFlag(LegsHideKneePads)
        )
            seams.Add("atr_lpd");
        if (coat.HasFlag(BodyHideGorget))
            seams.Add("atr_inr");
        else if (head.HasFlag(HeadHideNeck))
            seams.Add("atr_nek");
        if ((((ulong)coat >> 3) & 3) > (hands.HasFlag(HandsOverSleeve) ? 1UL : 0))
            seams.Add("atr_arm");
        else if (hands.HasFlag(HandsHideForearm))
        {
            seams.Add("atr_hij");
            if (hands.HasFlag(HandsHideElbow))
                seams.Add("atr_ude");
        }
        if ((((ulong)legs >> 18) & 3) > (boots.HasFlag(FeetHideAnkle) ? 1UL : 0))
            seams.UnionWith(["atr_leg", "atr_lpd"]);
        else if (boots.HasFlag(FeetHideCalf))
        {
            seams.Add("atr_sne");
            if (boots.HasFlag(FeetHideKnee))
                seams.Add("atr_hiz");
        }
        bool hideHair = false;
        if (
            c.Race == 7 && !head.HasFlag(HeadShowOnHrothgar)
            || c.Race == 8 && !head.HasFlag(HeadShowOnViera)
        )
            head = 0;
        switch (((ulong)head >> 41) & 7)
        {
            case 1:
            case 5 when c.Race is not (7 or 8):
                seams.Add("atr_kam");
                break;
            case 2 or 4 when c.Race == 4:
                seams.UnionWith(["atr_kam", "atr_sta"]);
                break;
            case 2 or 3 or 4:
                hideHair = true;
                break;
            case 6:
                seams.UnionWith(["atr_kam", "atr_bak"]);
                break;
        }
        bool tail =
            c.Race != 8
            && (
                coat != 0 && !coat.HasFlag(BodyShowTail) || legs != 0 && !legs.HasFlag(LegsShowTail)
            );
        return (slots, seams, hideHair, tail);
    }
}
