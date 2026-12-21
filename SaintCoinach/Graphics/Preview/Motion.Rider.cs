#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Threading;
using SC = SaintCoinach.IO;

namespace SaintCoinach.Graphics.Preview;

using Vector3 = System.Numerics.Vector3;

public sealed partial class Motion
{
    Action<float>? sampleRider;
    readonly string? mountKey;

    #region Properties

    public bool HasSeat => mountKey != null && boneIndices.ContainsKey("n_mount");
    public string? RiderClip { get; private set; }

    #endregion

    public enum RidingSupport
    {
        None,
        SeatOnly,
        WithPose,
    }

    // Resolve once per client and skeleton. Variants share a rig but may
    // reference model files absent from a partial installation.
    static readonly System.Runtime.CompilerServices.ConditionalWeakTable<
        SC.PackCollection,
        System.Collections.Concurrent.ConcurrentDictionary<string, RidingSupport>
    > seats = new();

    public static bool IsMonsterRig(string path) =>
        path.StartsWith("chara/monster/", StringComparison.OrdinalIgnoreCase);

    public static string MonsterSkeleton(ushort model) => MonsterSkeleton($"m{model:D4}");

    static string MonsterSkeleton(string key) =>
        $"chara/monster/{key}/skeleton/base/b0001/skl_{key}b0001.sklb";

    public static RidingSupport InspectMount(
        SC.PackCollection packs,
        string? modelPath,
        CancellationToken ct
    )
    {
        ct.ThrowIfCancellationRequested();
        if (modelPath == null || !IsMonsterRig(modelPath) || !packs.FileExists(modelPath))
            return RidingSupport.None;
        string key = modelPath.Split('/')[2];
        return seats
            .GetOrCreateValue(packs)
            .GetOrAdd(
                key,
                k =>
                {
                    var path = MonsterSkeleton(k);
                    try
                    {
                        if (
                            !packs.FileExists(path)
                            || !ReadRig(packs, path)
                                .Names.Contains("n_mount", StringComparer.OrdinalIgnoreCase)
                        )
                            return RidingSupport.None;
                    }
                    catch (Exception e)
                        when (e is not (OperationCanceledException or OutOfMemoryException))
                    {
                        System.Diagnostics.Debug.WriteLine(e.Message);
                        return RidingSupport.None;
                    }
                    return RiderBanks(packs, k, "c0101", ct).Any()
                        ? RidingSupport.WithPose
                        : RidingSupport.SeatOnly;
                }
            );
    }

    static System.Collections.Generic.IEnumerable<(
        SC.FileDefault File,
        PapFile.Clip[] Clips
    )> RiderBanks(
        SC.PackCollection packs,
        string key,
        string body,
        CancellationToken ct,
        int? number = null
    )
    {
        foreach (var rig in new[] { body, "c0101" }.Distinct())
            for (int i = number ?? 0; i <= (number ?? 1); i++)
            {
                ct.ThrowIfCancellationRequested();
                string suffix = i == 0 ? "" : i.ToString("D2");
                var path = $"chara/human/{rig}/animation/a0001/mt_{key}/resident/mount{suffix}.pap";
                PapFile.Clip[] clips;
                SC.FileDefault bank;
                try
                {
                    if (
                        !packs.TryGetFile(path, out var file)
                        || file is not SC.FileDefault f
                        || f.UncompressedLength > 48 << 20
                    )
                        continue;
                    bank = f;
                    clips = PapFile.ReadClipIndex(bank).Where(clip => clip.Index >= 0).ToArray();
                }
                catch (Exception e)
                    when (e is not (OperationCanceledException or OutOfMemoryException))
                {
                    System.Diagnostics.Debug.WriteLine(e.Message);
                    continue;
                }
                if (clips.Any(c => c.Name is "cbnm_mt_id0" or "cbnm_fmt_id0" or "cbbm_mt_id0"))
                    yield return (bank, clips);
            }
    }

    #region Fields

    // EID ids are attachment slots. Several seats can use the same animated bone.
    static readonly int[] seatIds = [79, 89, 90, 91, 99, 100, 101, 102];
    readonly Dictionary<int, (int Bone, Vector3 Offset)> anchors = new();
    readonly HashSet<int> occupied = new();
    Xiv.Mount? mount;

    #endregion
    public int SeatCount { get; private set; }
    public int RiderCount => occupied.Count;

    public void ConfigureSeats(
        SC.PackCollection packs,
        Xiv.SheetCatalog tables,
        string modelPath,
        int? modelRow = null
    )
    {
        if (!HasSeat || SeatCount > 0)
            return;
        SeatCount = 1;
        anchors[0] = (boneIndices["n_mount"], Vector3.Zero);
        try
        {
            mount = tables.Mount.FirstOrDefault(x =>
                x.ModelChara is { } model
                && (modelRow == null || model.RowId == modelRow)
                && model.Resource?.ModelPath == modelPath
            );
            if (mount == null || mount.ExtraSeats == 0)
                return;
            SeatCount = Math.Min(seatIds.Length, mount.ExtraSeats + 1);
            var path = $"chara/monster/{mountKey}/skeleton/base/b0001/eid_{mountKey}b0001.eid";
            if (
                !packs.TryGetFile(path, out var file)
                || file is not SC.FileDefault f
                || f.UncompressedLength > 1024 * 1024
            )
                return;
            foreach (var point in Inspection.EidFile.Read(f.GetData()).Points)
            {
                int slot = Array.IndexOf(seatIds, point.Id);
                if (
                    slot < 0
                    || slot >= SeatCount
                    || !boneIndices.TryGetValue(point.Bone, out int index)
                )
                    continue;
                var offset = point.Position;
                if (float.IsFinite(offset.LengthSquared()))
                    anchors[slot] = (index, offset);
            }
        }
        catch (Exception e) when (e is not (OperationCanceledException or OutOfMemoryException))
        {
            System.Diagnostics.Debug.WriteLine(e.Message);
        }
    }

    public float MountScale { get; private set; } = 1;

    public void AttachRider(
        SC.PackCollection packs,
        CharacterModel character,
        string movement,
        CancellationToken ct,
        Xiv.SheetCatalog tables,
        string modelPath,
        int slot = 0
    )
    {
        ConfigureSeats(packs, tables, modelPath);
        if (!anchors.TryGetValue(slot, out var anchor) || occupied.Contains(slot))
            throw new InvalidOperationException($"Seat {slot + 1} unavailable");
        int seat = anchor.Bone;
        // A monster rig may be shared by several unrelated bodies. Apply a
        // race scale only for a mount referencing this exact model path.
        int race = (character.Body / 100) switch
        {
            7 => 8,
            8 => 9,
            9 => 10,
            10 => 11,
            11 => 6,
            12 => 7,
            _ => character.Body / 100 - 1,
        };
        try
        {
            // The driver determines the scale of the whole vehicle.
            if (
                slot == 0
                && race >= 0
                && race < 18
                && mount?.MountCustomize?.Object1[race].Scale is > 0 and var percent
            )
                MountScale = percent / 100f;
        }
        catch (Exception e) when (e is not (OperationCanceledException or OutOfMemoryException))
        {
            System.Diagnostics.Debug.WriteLine(e.Message);
        }
        character = character with
        {
            Parts = character.Parts.Where(p => p.Attachment == null).ToArray(),
        };
        var body = character.Skeleton.Split('/')[2];
        var stance = movement.StartsWith("cbbm_") ? "cbbm" : "cbnm";
        var mode = movement.Contains("_fmt_") ? "fmt" : "mt";
        string suffix = movement.Contains("02f") ? "02f_lp0" : "id0";
        var names = new[]
        {
            $"{stance}_{mode}_{suffix}",
            $"cbnm_{mode}_{suffix}",
            $"cbnm_{mode}_id0",
            "cbnm_mt_id0",
            "cbnm_fmt_id0",
            "cbbm_mt_id0",
        }
            .Distinct()
            .ToArray();
        Motion? rider = null;
        string? failure = null;
        // Only borrow the matching human PAP. Monster rig, seat and meshes stay on the active release.
        string? LoadPose(SC.PackCollection source, string origin)
        {
            foreach (
                var (bank, clips) in RiderBanks(
                    source,
                    mountKey!,
                    body,
                    ct,
                    SeatCount > 1 ? slot + 1 : null
                )
            )
            {
                var clip = clips
                    .Where(x => names.Contains(x.Name))
                    .OrderBy(x => Array.IndexOf(names, x.Name))
                    .FirstOrDefault();
                if (clip.Name == null)
                    continue;
                try
                {
                    rider = new Motion(
                        packs,
                        bank.GetData(),
                        clip.Index,
                        character.Skeleton,
                        character.Paths,
                        ct,
                        character
                    );
                    return clip.Name + origin;
                }
                catch (Exception e)
                    when (e is not (OperationCanceledException or OutOfMemoryException))
                {
                    failure = e.Message;
                }
            }
            return null;
        }
        var pose =
            LoadPose(packs, "")
            ?? MaterialSources.TryPreview(packs, (client, name) => LoadPose(client, " · " + name));
        if (pose != null)
            RiderClip = pose;
        if (rider == null)
            throw new InvalidDataException(failure ?? "Missing human mount PAP for " + mountKey);
        // Separate output arrays also cover rigid parts with no skin weights.
        var parts = rider
            .Scene.Parts.Select(p =>
                (
                    source: p,
                    dest: p with
                    {
                        Positions = new Vector3[p.Positions.Length],
                        Normals = new Vector3[p.Normals.Length],
                    }
                )
            )
            .ToArray();
        void Place(float time)
        {
            rider.Sample(time % rider.Duration);
            // Keep the existing monster preview in model space.
            var transform =
                Matrix4x4.CreateScale(1 / MountScale)
                * Matrix4x4.CreateTranslation(anchor.Offset)
                * world[seat];
            foreach (var (source, dest) in parts)
                for (int i = 0; i < source.Positions.Length; i++)
                {
                    dest.Positions[i] = Vector3.Transform(source.Positions[i], transform);
                    dest.Normals[i] = Vector3.TransformNormal(source.Normals[i], world[seat]);
                }
        }
        Place(0);
        Scene.AddRider(parts.Select(x => x.dest).ToArray());
        occupied.Add(slot);
        sampleRider += Place;
    }
}
