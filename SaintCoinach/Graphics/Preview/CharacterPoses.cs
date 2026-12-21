#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Text;
using System.Threading;
using SaintCoinach.Xiv;
using Slot = SaintCoinach.Xiv.EquipmentSlot;

namespace SaintCoinach.Graphics.Preview;

using SaintCoinach.Graphics.Scene;
using Vector3 = System.Numerics.Vector3;

public enum WeaponDisplay
{
    Auto,
    Drawn,
    Sheathed,
    Hidden,
}

public sealed record CharacterPose(
    CharacterModel Model,
    Scene Scene,
    Motion? Animation,
    string Label
);

public sealed partial class CharacterBuilder
{
    byte[] Resource(string path)
    {
        try
        {
            if (packs.TryGetFile(path, out var file) && file.CommonHeader.Length < 1 << 20)
                return file.GetData();
        }
        catch (Exception e) when (e is not (OperationCanceledException or OutOfMemoryException)) { }
        return [];
    }

    #region Fields

    readonly System.Collections.Concurrent.ConcurrentDictionary<
        string,
        Inspection.WeaponType[]
    > weaponTypes = new();

    #endregion

    string WeaponType(int id, string table)
    {
        var types = weaponTypes.GetOrAdd(
            table,
            key =>
            {
                var data = Resource($"chara/xls/weapontype/{key}.wtd");
                if (data.Length < 4)
                    return [];
                try
                {
                    return Inspection.WeaponType.Read(data);
                }
                catch (InvalidDataException)
                {
                    return [];
                }
            }
        );
        return id < 0 ? "emp" : Inspection.WeaponType.Lookup(types, (uint)id) ?? "emp";
    }

    CharacterPart[] AttachWeapons(
        CharacterPreset c,
        int body,
        List<CharacterPart> parts,
        WeaponDisplay mode
    )
    {
        if (mode == WeaponDisplay.Hidden)
            return parts.Where(x => x.Attachment == null).ToArray();
        if (!parts.Any(x => x.Attachment != null))
            return parts.ToArray();
        for (int index = 0; index < parts.Count; index++)
            if (parts[index].Attachment != null)
                parts[index] = parts[index] with { Drawn = mode != WeaponDisplay.Sheathed };
        var data = Resource($"chara/xls/attachoffset/c{body:D4}.atch");
        if (data.Length < 4)
            data = Resource($"chara/xls/attachoffset/c{c.Body:D4}.atch");
        if (data.Length < 4)
            data = Resource("chara/xls/attachoffset/c0101.atch");
        if (data.Length < 4)
            return parts.ToArray();
        Inspection.AtchFile table;
        try
        {
            table = Inspection.AtchFile.Read(data);
        }
        catch (InvalidDataException)
        {
            return parts.ToArray();
        }
        int width = table.StateCount;
        if (width < 2)
            return parts.ToArray();
        for (int i = 0; i < parts.Count; i++)
        {
            var part = parts[i];
            if (part.Slot is not (Slot.MainHand or Slot.OffHand))
                continue;
            var slot = part.Slot.Value;

            string code = WeaponType((int)(c.Equipment[slot].Model & 65535), "attach");
            bool mirror =
                slot == Slot.OffHand && code is "clw" or "cls" or "chk" or "dgr" or "bld" or "bl2";
            if (table.Points.FirstOrDefault(point => point.Tag == code) is not { } point)
                continue;
            WeaponAnchor? ReadAnchor(int column)
            {
                var state = point.States[column];
                string name = state.Bone;
                if (name.Length == 0)
                    return null;
                if (mirror && column == 1)
                    name =
                        name.EndsWith("_r") ? name[..^1] + "l"
                        : name.EndsWith("_l") ? name[..^1] + "r"
                        : name;
                var rotation = state.Rotation;
                if (
                    !(state.Scale > 0 && state.Scale < 10)
                    || !float.IsFinite(state.Offset.LengthSquared() + rotation.LengthSquared())
                )
                    return null;
                return new(
                    name,
                    Matrix4x4.CreateScale(state.Scale)
                        * Matrix4x4.CreateFromYawPitchRoll(rotation.Y, rotation.X, rotation.Z)
                        * Matrix4x4.CreateTranslation(state.Offset)
                );
            }
            var battle = ReadAnchor(mirror && width > 3 ? 3 : 0);
            var rest = ReadAnchor(1);
            var selected = part.Drawn ? battle : rest;
            parts[i] = part with
            {
                Anchor = selected?.Bone,
                Offset = selected?.Offset ?? part.Offset,
                BattleAnchor = battle,
                RestAnchor = rest,
            };
        }
        return parts.ToArray();
    }

    public void EquipPreview(CharacterPreset copy, Slot slot, Garment? gear)
    {
        if (
            slot == Slot.MainHand
            && copy.Equipment.TryGetValue(slot, out var old)
            && old.Id > 0
            && copy.Equipment.GetValueOrDefault(Slot.OffHand)?.Id == old.Id
        )
            copy.Equipment.Remove(Slot.OffHand);
        Equip(copy, slot, gear);
        if (
            slot != Slot.MainHand
            || gear == null
            || gear.Id <= 0
            || !tables.Item.TryGetRow(gear.Id, out var item)
            || item.ModelSub.Value1 <= 0
            || item.ModelMain.ToInt64() != gear.Model
        )
            return;
        var partner = new Garment(item.RowId, gear.Name, item.ModelSub.ToInt64(), []);
        if (Available(copy, Slot.OffHand, partner))
        {
            copy.Equipment[slot] = gear with
            {
                Blocked = gear.Blocked.Where(x => x != Slot.OffHand).ToArray(),
            };
            copy.Equipment[Slot.OffHand] = partner;
        }
    }

    public CharacterPreset TryOn(CharacterPreset source, object selection, bool sub = false)
    {
        var copy = source.Copy();
        if (selection is Item item && item.EquipSlotCategory is { } category)
        {
            var allowed = category.PossibleSlots.Where(slots.ContainsKey).ToArray();
            if (allowed.Length == 0)
                throw new InvalidDataException("No wearable slot.");
            var slot = allowed[0];
            var key = sub ? item.ModelSub : item.ModelMain;
            if (key.Value1 <= 0)
                throw new InvalidDataException("No model for this slot.");
            var blocked = category.BlockedSlots.ToArray();
            var gear = new Garment(item.RowId, item.Name.ToString(), key.ToInt64(), blocked);
            EquipPreview(copy, slot, gear);
        }
        else if (selection is EquipmentModel raw)
        {
            int w = raw.Id / 10000;
            var slot =
                raw.Slot
                ?? (
                    WeaponType(w, "attach")
                        is "sld"
                            or "qvr"
                            or "plt"
                            or "ksh"
                            or "crd"
                            or "orb"
                            or "bag"
                        ? Slot.OffHand
                        : Slot.MainHand
                );
            long key =
                raw.Slot == null
                    ? w + ((long)(raw.Id % 10000) << 16) + (1L << 32)
                    : raw.Id % 10000 + (1L << 16);
            EquipPreview(copy, slot, new(0, Path.GetFileNameWithoutExtension(raw.Path), key, []));
        }
        else
            throw new InvalidDataException("Select equipment to try on.");
        return copy;
    }

    public WeaponDisplay EmoteWeapons(int id)
    {
        try
        {
            if (id > 0 && tables.Emote.TryGetRow(id, out var row))
            {
                if (row.DrawsWeapon)
                    return WeaponDisplay.Drawn;
                if (row.SheathesWeapon)
                    return WeaponDisplay.Sheathed;
            }
        }
        catch (Exception e) when (e is not (OperationCanceledException or OutOfMemoryException)) { }
        return id == 93 ? WeaponDisplay.Drawn : WeaponDisplay.Sheathed;
    }

    public CharacterPose Pose(
        CharacterPreset c,
        int emote,
        WeaponDisplay mode,
        CancellationToken ct,
        WeaponDisplay? previousMode = null
    )
    {
        if (previousMode == WeaponDisplay.Auto)
            previousMode = EmoteWeapons(emote);
        if (mode == WeaponDisplay.Auto)
            mode = EmoteWeapons(emote);
        var model = Resolve(c, ct, mode);
        if (emote < 0)
            return new(model, model.Preview(packs, ct), null, "T-pose");
        int weapon = (int)((c.Equipment.GetValueOrDefault(Slot.MainHand)?.Model ?? 0) & 65535);
        string main = WeaponType(weapon, "motion");
        string bank = main switch
        {
            "swd" or "stf" or "jst" => $"bt_{main}_sld",
            "clw" or "dgr" or "chk" or "bld" => $"bt_{main}_{main}",
            "brs" => "bt_brs_plt",
            "2js" or "2st" => "bt_rod_emp",
            "emp" => "bt_emp_emp",
            _ => $"bt_{main}_emp",
        };
        if (weapon == 0 && c.Equipment.ContainsKey(Slot.OffHand))
            bank = "bt_swd_sld";
        string? key = null;
        try
        {
            if (emote > 0 && tables.Emote.TryGetRow(emote, out var row))
                key = row
                    .ActionTimeline.Select(x => x?.Key.ToString())
                    .FirstOrDefault(x => x?.EndsWith("_loop") == true);
        }
        catch (Exception e) when (e is not (OperationCanceledException or OutOfMemoryException)) { }
        var choices = new List<(string Path, string Label)>();
        if (!string.IsNullOrEmpty(key))
            choices.Add(((key.Contains("/b_") ? bank : "bt_common") + "/" + key, "Emote " + emote));
        if (emote == 93 && weapon == 0 && key != null)
            choices.Add(("bt_clw_clw/" + key, "Emote 93 (fists)"));
        if (mode == WeaponDisplay.Drawn && (weapon > 0 || c.Equipment.ContainsKey(Slot.OffHand)))
            choices.Add((bank + "/resident/idle", "Battle idle"));
        choices.Add(("bt_common/resident/idle", "Idle"));
        foreach (var (path, label) in choices)
        foreach (int body in new[] { model.Body, c.Body, 101 }.Distinct())
        {
            ct.ThrowIfCancellationRequested();
            try
            {
                var pap = $"chara/human/c{body:D4}/animation/a0001/{path}.pap";
                if (!packs.TryGetFile(pap, out var file) || file.CommonHeader.Length > 48 << 20)
                    continue;
                var bytes = file.GetData();
                var clip = PapFile
                    .ReadClips(bytes)
                    .FirstOrDefault(x =>
                        x.Index >= 0
                        && (
                            path.EndsWith("/idle") ? x.Name.EndsWith("_id0") : x.Name.EndsWith("lp")
                        )
                    );
                if (clip.Name == null)
                    continue;
                Motion? motion = null;
                if (
                    emote == 0
                    && previousMode is WeaponDisplay.Drawn or WeaponDisplay.Sheathed
                    && previousMode != mode
                    && mode is WeaponDisplay.Drawn or WeaponDisplay.Sheathed
                    && model.Parts.Any(part => part.Attachment != null)
                )
                {
                    string transition =
                        mode == WeaponDisplay.Drawn ? "event_bt_active" : "event_bt_deactive";
                    string pathToEvent =
                        $"chara/human/c{body:D4}/animation/a0001/{bank}/event/{transition}.pap";
                    motion = TransitionToIdle(model, pathToEvent, mode, bytes, clip.Index, ct);
                }
                motion ??= new Motion(
                    packs,
                    bytes,
                    clip.Index,
                    model.Skeleton,
                    model.Paths,
                    ct,
                    model
                );
                if (motion.Duration > 0)
                {
                    motion.Sample(0);
                    motion.Scene.FrameCharacter();
                    return new(model, motion.Scene, motion, label);
                }
            }
            catch (Exception e) when (e is not (OperationCanceledException or OutOfMemoryException))
            { }
        }
        return new(model, model.Preview(packs, ct), null, "T-pose");
    }

    private Motion? TransitionToIdle(
        CharacterModel model,
        string path,
        WeaponDisplay mode,
        byte[] idle,
        int idleIndex,
        CancellationToken ct
    )
    {
        if (!packs.TryGetFile(path, out var eventFile) || eventFile.CommonHeader.Length > 48 << 20)
            return null;
        try
        {
            var bytes = eventFile.GetData();
            var clip = PapFile
                .ReadClips(bytes)
                .FirstOrDefault(entry =>
                    entry.Index >= 0
                    && entry.Name.EndsWith(
                        Path.GetFileNameWithoutExtension(path),
                        StringComparison.Ordinal
                    )
                );
            if (clip.Name == null)
                return null;
            string key = mode == WeaponDisplay.Drawn ? "weapon/active" : "weapon/deactive";
            var start = model with
            {
                Parts = model
                    .Parts.Select(part =>
                        part.Attachment == null ? part : part with { WeaponTimeline = key }
                    )
                    .ToArray(),
            };
            var transition = new Motion(
                packs,
                bytes,
                clip.Index,
                model.Skeleton,
                model.Paths,
                ct,
                start
            );
            transition.AppendIdle(idle, idleIndex, mode, ct);
            return transition;
        }
        catch (Exception error)
            when (error is not (OperationCanceledException or OutOfMemoryException))
        {
            return null;
        }
    }
}
