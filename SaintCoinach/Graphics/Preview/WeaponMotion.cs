#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Threading;
using SaintCoinach.Inspection;
using Slot = SaintCoinach.Xiv.EquipmentSlot;

namespace SaintCoinach.Graphics.Preview;

using SaintCoinach.Graphics.Effect;

public sealed partial class CharacterBuilder
{
    public CharacterModel ForTimeline(
        CharacterPreset preset,
        TimelineClip clip,
        byte[] pap,
        int emote,
        CancellationToken ct
    )
    {
        var mode = emote > 0 ? EmoteWeapons(emote) : WeaponDisplay.Drawn;
        if (clip.WeaponKey is "weapon/normal_idle" or "weapon/deactive")
            mode = WeaponDisplay.Sheathed;
        else if (clip.WeaponKey is "weapon/active" or "weapon/battle_idle")
            mode = WeaponDisplay.Drawn;
        var model = Resolve(preset, ct, mode);
        var parts = model
            .Parts.Select(part =>
                part.Attachment == null ? part : part with { WeaponTimeline = clip.WeaponKey }
            )
            .ToList();
        try
        {
            var index = PapFile.ReadClips(pap).FirstOrDefault(x => x.Name == clip.Clip).Index;
            foreach (var prop in AssetInspector.HeldProps(pap, index).Distinct())
            {
                ct.ThrowIfCancellationRequested();
                var copy = preset.Copy();
                copy.Equipment[Slot.MainHand] = new(0, "Prop", prop.Model, []);
                if (FindModel(model.Body, Slot.MainHand, prop.Model) is not { } found)
                {
                    model = model with
                    {
                        Warnings =
                        [
                            .. model.Warnings,
                            $"Missing prop w{prop.Model & 65535:D4} b{(prop.Model >> 16) & 65535:D4}",
                        ],
                    };
                    continue;
                }
                var piece = new CharacterPart(
                    found.Path,
                    found.Resource?.Open(packs)?.Variant,
                    Slot.MainHand
                );
                var attached = AttachWeapons(copy, model.Body, [piece], WeaponDisplay.Drawn)[0];
                parts.RemoveAll(part => part.Slot == Slot.MainHand && part.PropFrames == null);
                if (parts.Count >= 24)
                {
                    model = model with
                    {
                        Warnings = [.. model.Warnings, "Character part limit reached"],
                    };
                    break;
                }
                parts.Add(attached with { PropFrames = (prop.Start, prop.End) });
            }
        }
        catch (Exception e) when (e is not (OperationCanceledException or OutOfMemoryException))
        {
            model = model with { Warnings = [.. model.Warnings, e.Message] };
        }
        return model with { Parts = parts.ToArray() };
    }
}

public sealed partial class Motion
{
    #region Fields

    float attachmentTime;
    float weaponTime;

    #endregion

    public sealed record WeaponEffect(Effect Fx, int Bone, Matrix4x4 Offset);

    #region Properties

    public List<WeaponEffect> WeaponEffects { get; } = [];

    #endregion

    public EffectPose WeaponPose(WeaponEffect fx)
    {
        var matrix = fx.Offset * world[fx.Bone];
        matrix.Translation *= height;
        return new EffectPose(boneIndices, world, height, 0) { WeaponRoot = matrix };
    }

    private bool loopWeapon;
    public string? WeaponClip { get; private set; }
    public int? MainHandBoneIndex { get; private set; }
    readonly List<Action<TimelineClip, int, CancellationToken>> weaponSteps = [];

    internal static Motion? WeaponAnimation(
        IO.PackCollection packs,
        CharacterPart part,
        CancellationToken ct
    )
    {
        if (!part.Path.StartsWith("chara/weapon/") || part.PropFrames != null)
            return null;
        try
        {
            var root = part.Path.Split("/obj/")[0];
            if (
                !packs.TryGetFile(
                    root + "/animation/a0001/wp_common/resident/weapon.pap",
                    out var file
                )
                || file.CommonHeader.Length > 48 << 20
            )
                return null;
            var bytes = file.GetData();
            var clips = PapFile.ReadClips(bytes).ToArray();
            string idle = part.Drawn ? "weapon/battle_idle" : "weapon/normal_idle";
            foreach (string key in new[] { part.WeaponTimeline ?? idle, idle }.Distinct())
            {
                var events = AssetInspector.ReadActionTimeline(packs, key)?.Events;
                if (events == null)
                    continue;
                foreach (var evt in events.Where(e => e.Type == TimelineReferenceKind.Motion))
                {
                    var clip = clips.FirstOrDefault(c => c.Name == evt.Value);
                    if (clip.Name != null)
                        return new Motion(
                            packs,
                            bytes,
                            clip.Index,
                            Defaults(bytes).Skeleton,
                            part.Path,
                            ct,
                            variant: part.Material
                        )
                        {
                            WeaponClip = clip.Name,
                            loopWeapon = key is "weapon/battle_idle" or "weapon/normal_idle",
                        };
                }
            }
        }
        catch (Exception e) when (e is not (OperationCanceledException or OutOfMemoryException)) { }
        return null;
    }

    WeaponEffect? LoadWeaponEffect(
        IO.PackCollection packs,
        CharacterPart part,
        int bone,
        CancellationToken ct
    )
    {
        if (part.PropFrames != null || part.Material?.VfxId is not > 0)
            return null;
        string path =
            part.Path.Split("/model/")[0] + $"/vfx/eff/vw{part.Material.Value.VfxId:D4}.avfx";
        try
        {
            if (packs.TryGetFile(path, out var file) && file.CommonHeader.Length < 48 << 20)
                return new(new Effect(packs, file.GetData(), ct), bone, part.Offset);
        }
        catch (Exception e) when (e is not (OperationCanceledException or OutOfMemoryException)) { }
        return null;
    }

    public float IdleStart { get; private set; }

    // The character viewer repeats only the idle tail, never the equip gesture.
    public float PreviewTime(float elapsed) =>
        elapsed < IdleStart || Duration <= IdleStart
            ? elapsed
            : IdleStart + (elapsed - IdleStart) % (Duration - IdleStart);

    internal void AppendIdle(byte[] idle, int index, WeaponDisplay mode, CancellationToken token)
    {
        int frame = Math.Max(1, (int)MathF.Round(Duration * FrameRate));
        Append(idle, index, frame, true);
        IdleStart = frame / FrameRate;
        var step = new TimelineClip("")
        {
            WeaponKey = mode == WeaponDisplay.Drawn ? "weapon/battle_idle" : "weapon/normal_idle",
        };
        foreach (var add in weaponSteps)
            add(step, clips.Count, token);
    }

    private readonly record struct WeaponFrame(Motion? Animation, int Bone, Matrix4x4 Offset);

    // Without an explicit attach cue, choose the pose where the two ATCH
    // origins are closest. Evaluate only bone transforms, never the entire mesh.
    private float? FindHandoff(
        Clip clip,
        WeaponFrame hand,
        WeaponFrame sheath,
        CancellationToken token
    )
    {
        if (hand.Bone == sheath.Bone || clip.Sampler.Duration > 10)
            return null;
        var transforms = new Matrix4x4[rest.Length];
        float minimum = float.PositiveInfinity;
        float? time = null;
        int last = (int)(clip.Sampler.Duration * 30);
        for (int frame = 1; frame < last; frame++)
        {
            token.ThrowIfCancellationRequested();
            rest.CopyTo(transforms, 0);
            SampleBody(clip, frame / 30f, transforms);
            for (int i = 0; i < transforms.Length; i++)
                if (parents[i] >= 0)
                    transforms[i] *= transforms[parents[i]];
            var firstOrigin = (hand.Offset * transforms[hand.Bone]).Translation;
            var secondOrigin = (sheath.Offset * transforms[sheath.Bone]).Translation;
            float distance = System.Numerics.Vector3.DistanceSquared(firstOrigin, secondOrigin);
            if (distance >= minimum || !float.IsFinite(distance))
                continue;
            minimum = distance;
            time = frame / 30f;
        }
        return time;
    }

    private WeaponFrame BlendAttachment(WeaponFrame from, WeaponFrame to, float amount)
    {
        if (amount <= 0)
            return from;
        if (amount >= 1)
            return to;
        var start = from.Offset * world[from.Bone];
        var end = to.Offset * world[to.Bone];
        if (
            !Matrix4x4.Decompose(start, out var scaleA, out var rotationA, out var positionA)
            || !Matrix4x4.Decompose(end, out var scaleB, out var rotationB, out var positionB)
            || !Matrix4x4.Invert(world[to.Bone], out var inverseBone)
        )
            return amount < .5f ? from : to;
        var transform = Compose(
            System.Numerics.Vector3.Lerp(positionA, positionB, amount),
            Quaternion.Slerp(rotationA, rotationB, amount),
            System.Numerics.Vector3.Lerp(scaleA, scaleB, amount)
        );
        return to with { Offset = transform * inverseBone };
    }

    private readonly record struct WeaponStage(
        bool Drawn,
        Motion? Action,
        Motion? Idle,
        float? Handoff
    );

    // Resolve each stage from its timeline key so seeking and reversing do not
    // depend on which frame was sampled previously.
    private Func<WeaponFrame> BindWeapon(
        IO.PackCollection packs,
        CharacterPart part,
        int defaultBone,
        CancellationToken ct
    )
    {
        WeaponFrame Frame(bool drawn, Motion? animation)
        {
            var anchor = drawn ? part.BattleAnchor : part.RestAnchor;
            if (anchor is { } point && boneIndices.TryGetValue(point.Bone, out int bone))
                return new(animation, bone, point.Offset);
            return new(animation, defaultBone, part.Offset);
        }

        var current = Frame(part.Drawn, null);
        if (part.PropFrames != null)
            return () => current;
        var animations = new Dictionary<string, Motion?>(StringComparer.Ordinal);
        var stages = new Dictionary<int, WeaponStage>();
        WeaponEffect? glow = null;
        bool checkedGlow = false;
        void AddStage(string? key, int stage, CancellationToken token)
        {
            bool drawn = key switch
            {
                "weapon/normal_idle" or "weapon/deactive" => false,
                "weapon/battle_idle" or "weapon/active" => true,
                null when stages.TryGetValue(stage - 1, out var previous) => previous.Drawn,
                _ => part.Drawn,
            };
            Motion? Load(string timeline)
            {
                if (!animations.TryGetValue(timeline, out var animation))
                    animations[timeline] = animation = WeaponAnimation(
                        packs,
                        part with
                        {
                            WeaponTimeline = timeline,
                            Drawn = drawn,
                        },
                        token
                    );
                return animation;
            }
            var idle = Load(drawn ? "weapon/battle_idle" : "weapon/normal_idle");
            var action = key == null ? null : Load(key);
            var handoff = key is "weapon/active" or "weapon/deactive"
                ? FindHandoff(
                    stage == 0 ? first : clips[stage - 1].Clip,
                    Frame(true, null),
                    Frame(false, null),
                    token
                )
                : null;
            stages[stage] = new(drawn, action?.loopWeapon == false ? action : null, idle, handoff);
            if (!checkedGlow && (drawn || key == "weapon/deactive"))
            {
                checkedGlow = true;
                var active = Frame(true, null);
                glow = LoadWeaponEffect(
                    packs,
                    part with
                    {
                        Offset = active.Offset,
                    },
                    active.Bone,
                    token
                );
            }
        }
        AddStage(part.WeaponTimeline, 0, ct);
        weaponSteps.Add((step, stage, token) => AddStage(step.WeaponKey, stage, token));
        skins.Add(_ =>
        {
            var stage = stages.GetValueOrDefault(CurrentClip, stages[0]);
            float time = Math.Max(0, weaponTime);
            float duration = stage.Action?.Duration ?? 0;
            bool playing = time < duration;
            var source = playing ? stage.Action : stage.Idle;
            bool drawn = playing || stage.Drawn;
            if (stage.Handoff is float handoff)
            {
                // Interpolate across the two samples on either side of contact.
                float progress = Math.Clamp((attachmentTime - handoff) * 15 + .5f, 0, 1);
                current = BlendAttachment(
                    Frame(!stage.Drawn, source),
                    Frame(stage.Drawn, source),
                    progress
                );
                drawn = stage.Drawn == (progress >= .5f);
            }
            else
                current = Frame(drawn, source);
            if (part.Slot == Slot.MainHand)
                MainHandBoneIndex = current.Bone;
            if (drawn && glow != null)
                WeaponEffects.Add(glow with { Bone = current.Bone, Offset = current.Offset });
            if (source == null)
                return;
            WeaponClip ??= source.WeaponClip;
            source.Sample(playing ? time : (time - duration) % source.Duration);
        });
        return () => current;
    }
}
