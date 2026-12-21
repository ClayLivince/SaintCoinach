#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using SaintCoinach.Ex;
using SaintCoinach.Graphics.Sgb;
using SaintCoinach.Inspection;

namespace SaintCoinach.Graphics.Cutscene;

using SaintCoinach.Graphics.Preview;
using SaintCoinach.Graphics.Scene;

public sealed record CutsceneInstance(
    CutsceneParticipant Participant,
    string Source,
    Scene? Model,
    string? Warning,
    CharacterModel? Character
)
{
    // m9994 is a single unit cube. Its placement is still needed by effects
    // and cameras, but the debug geometry should not occlude the shot.
    public bool IsAnchorOnly =>
        Model is { Triangles: 12 }
        && Model.ModelPaths.Any(path =>
            path.Equals(
                "chara/monster/m9994/obj/body/b0001/model/m9994b0001.mdl",
                StringComparison.OrdinalIgnoreCase
            )
        );
}

public sealed record CutsceneCharacter(
    uint ActorId,
    string Name,
    int? ResidentId,
    int? BattleNpcId,
    bool Player,
    bool StandIn
);

public static class CutsceneCast
{
    // Stand-ins used by XIViewer's character/npcs.rs when no live party is available.
    const int Party = 1034882,
        Chocobo = 1006001;

    private static int ActorBase(LayerData.HelperObject helper) =>
        helper.Kind switch
        {
            3 or 12 or 13 when !helper.ForcesBaseId => Party,
            11 => Chocobo,
            _ => (int)helper.BaseId,
        };

    public static IEnumerable<CutsceneCharacter> Characters(
        CutsceneSequence sequence,
        ExCollection data
    )
    {
        var names = data.CanReadSheet<Xiv.ENpcResident>()
            ? data.GetSheet<Xiv.ENpcResident>()
            : null;
        foreach (var actor in sequence.Participants)
        {
            if (
                actor.Instance.Data is not LayerData.HelperObject helper
                || helper.Kind is not (2 or 3 or 4 or 5 or 11 or 12 or 13)
            )
                continue;
            bool player = helper.Kind == 2;
            bool standIn =
                helper.Kind == 11 || (helper.Kind is 3 or 12 or 13 && !helper.ForcesBaseId);
            int id = ActorBase(helper);
            int? resident = !player && helper.Kind != 5 && id > 0 && !standIn ? id : null;
            string name = actor.Name;
            if (
                resident is int row
                && names?.TryGetRow(row, out var value) == true
                && value.Singular.ToString() is { Length: > 0 } label
            )
                name = label;
            yield return new(
                actor.Id,
                name,
                resident,
                helper.Kind == 5 && id > 0 ? id : null,
                player,
                standIn
            );
        }
    }

    public static IEnumerable<CutsceneInstance> Resolve(
        CutsceneSequence sequence,
        ExCollection gameData,
        CharacterPreset? player,
        CancellationToken token
    )
    {
        var packs = gameData.Packs;
        var cache = new Dictionary<string, (Scene Model, CharacterModel? Character)>();
        CharacterBuilder? builder = null;
        var firstCue = sequence
            .Tracks.Motions.GroupBy(cue => cue.Participant)
            .ToDictionary(group => group.Key, group => group.Min(cue => cue.Start));
        // If the preview reaches its geometry budget, keep the player and speaking cast ahead of scenery.
        foreach (
            var actor in sequence.Participants.OrderBy(actor =>
                actor.Instance?.Data is LayerData.HelperObject { Kind: 2 }
                    ? int.MinValue
                    : firstCue.GetValueOrDefault(actor.Id, int.MaxValue)
            )
        )
        {
            token.ThrowIfCancellationRequested();
            if (actor.Instance?.Data is not LayerData.HelperObject helper)
                continue;
            uint kind = helper.Kind;
            int id = ActorBase(helper);
            var weapon =
                kind == 10
                    ? gameData.Tables.GetModelResource(
                        Xiv.EquipmentSlot.MainHand,
                        new Xiv.Quad
                        {
                            Value1 = (short)helper.WeaponSkeletonId,
                            Value2 = (short)helper.WeaponPatternId,
                            Value3 = (short)helper.WeaponImageChangeId,
                        }
                    )
                    : null;
            string source = kind switch
            {
                2 when player != null => "Player",
                2 or 3 or 4 or 11 or 12 or 13 => "ENpcBase/" + id,
                5 => "BNpcBase/" + id,
                10 when weapon != null => $"{weapon.ModelPath} / IMC {weapon.VariantIndex}",
                8 or 9 when helper.NestedInstance is { } nested => nested.AssetPath ?? "",
                _ => "",
            };
            if (source.Length == 0)
            {
                yield return new(actor, $"Helper {kind} / {id}", null, "Unresolved", null);
                continue;
            }
            Scene? model = null;
            CharacterModel? character = null;
            string? warning = null;
            try
            {
                if (cache.TryGetValue(source, out var existing))
                    (model, character) = existing;
                else
                {
                    model = Load();
                    if (model.Parts.Count == 0)
                        throw new InvalidOperationException("Empty model");
                    cache.Add(source, (model, character));
                }
            }
            catch (Exception ex)
                when (ex is not (OperationCanceledException or OutOfMemoryException))
            {
                model = null;
                warning = ex.Message;
            }
            yield return new(actor, source, model, warning, character);

            Scene Load()
            {
                if (weapon != null)
                {
                    var resolved =
                        weapon.Open(packs)
                        ?? throw new System.IO.InvalidDataException(
                            $"Missing weapon model or variant {source}"
                        );
                    return Scene.FromModel(resolved.File, token, resolved.Variant);
                }
                if (kind == 8 && packs.GetFile(source) is ModelFile mdl)
                    return Scene.FromModel(mdl, token);
                if (kind == 9)
                    return Scene.FromFurniture(new SgbFile(packs.GetFile(source)), token);
                if (kind == 8)
                    throw new InvalidOperationException("Missing prop");
                if (source != "Player")
                {
                    if (id <= 0)
                        throw new InvalidOperationException("Missing NPC ID");
                    int? actorModel =
                        kind == 5
                            ? gameData.GetSheet<Xiv.BNpcBase>().TryGetRow(id, out var enemy)
                                ? enemy.ModelCharaId
                                : null
                            : gameData.GetSheet<Xiv.ENpcBase>().TryGetRow(id, out var resident)
                                ? resident.ModelCharaId
                                : null;
                    int modelId =
                        actorModel
                        ?? throw new System.IO.InvalidDataException($"Missing actor row {source}");
                    if (
                        modelId > 0
                        && gameData.Tables.ModelChara.TryGetRow(modelId, out var info)
                        && info.Type != 1
                    )
                        return Scene.FromCharacter(packs, info, null, token);
                    if (kind == 5)
                        throw new InvalidOperationException($"Unresolved battle model {modelId}");
                }
                builder ??= new CharacterBuilder(gameData);
                var preset =
                    source == "Player"
                        ? player!.Copy()
                        : builder.Import(new NpcChoice(id, actor.Name));
                character = builder.Resolve(preset, token);
                return character.Preview(packs, token);
            }
        }
    }
}
