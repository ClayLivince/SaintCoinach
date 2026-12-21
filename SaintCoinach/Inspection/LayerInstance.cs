#nullable enable
using System;
using System.IO;
using System.Numerics;

namespace SaintCoinach.Inspection;

public sealed partial record LayerInstance(
    LayerKind Kind,
    uint Id,
    string Name,
    Vector3 Position,
    Vector3 Rotation,
    Vector3 Scale,
    LayerData? Data,
    ReadOnlyMemory<byte> Payload,
    string? Diagnostic
)
{
    public static LayerInstance Read(ReadOnlyMemory<byte> data, int start, int end) =>
        Parse(new AssetBuffer(data), start, end, 0);

    internal static LayerInstance Parse(AssetBuffer b, int start, int end, int depth)
    {
        var row = b.Slice(start, end - start);
        row.Check(0, 48);
        var kind = (LayerKind)row.ReadInt32(0);
        LayerData? data = null;
        string? diagnostic = null;
        try
        {
            data = ReadPayload(kind, row.Slice(48, row.Length - 48), b, start);
            data = ReadReferences(data, row, b, start, end, depth);
        }
        catch (Exception ex) when (ex is InvalidDataException or OverflowException)
        {
            // Preserve the fixed fields even if a referenced structure cannot be read.
            diagnostic = ex.Message;
        }
        int name = row.ReadInt32(8);
        return new(
            kind,
            row.ReadUInt32(4),
            name == 0 ? "" : b.Text(checked(start + name)),
            row.ReadVector3(12),
            row.ReadVector3(24),
            row.ReadVector3(36),
            data,
            row.Data[48..],
            diagnostic
        );
    }

    public string? AssetPath => (Data as ILayerAsset)?.AssetPath;

    private static LayerData? ReadReferences(
        LayerData? data,
        AssetBuffer row,
        AssetBuffer file,
        int start,
        int end,
        int depth
    )
    {
        switch (data)
        {
            case LayerData.SharedGroup { MovePathOffset: > 0 } group:
            {
                int move = group.MovePathOffset,
                    overrides = group.OverridesOffset;
                var view = file.Slice(checked(start + move), 60);
                return group with
                {
                    OverrideData =
                        overrides > 0 && overrides <= move
                            ? file.Slice(checked(start + overrides), move - overrides).Data
                            : default,
                    Movement = new LayerData.MovePath(
                        Mode: view.ReadInt32(0),
                        AutoPlay: view.ReadByte(4) != 0,
                        Time: view.ReadUInt16(6),
                        LoopPlayback: view.ReadByte(8) != 0,
                        Reverse: view.ReadByte(9) != 0,
                        Rotation: view.ReadInt32(12),
                        AccelerateTime: view.ReadUInt16(16),
                        DecelerateTime: view.ReadUInt16(18),
                        VerticalSwingRange0: view.ReadSingle(20),
                        VerticalSwingRange1: view.ReadSingle(24),
                        HorizontalSwingRange0: view.ReadSingle(28),
                        HorizontalSwingRange1: view.ReadSingle(32),
                        SwingMoveSpeedRange0: view.ReadSingle(36),
                        SwingMoveSpeedRange1: view.ReadSingle(40),
                        SwingRotation0: view.ReadSingle(44),
                        SwingRotation1: view.ReadSingle(48),
                        SwingRotationSpeedRange0: view.ReadSingle(52),
                        SwingRotationSpeedRange1: view.ReadSingle(56)
                    ),
                };
            }
            case LayerData.Sound { ParametersOffset: > 0 } sound:
            {
                int param = checked(start + sound.ParametersOffset);
                var view = file.Slice(param, 20);
                var parameters = new LayerData.SoundParameters(
                    Kind: view.ReadInt32(0),
                    AutoPlay: view.ReadByte(4) != 0,
                    NoFarClip: view.ReadByte(5) != 0,
                    BinaryOffset: view.ReadInt32(8),
                    BinarySize: view.ReadInt32(12),
                    PointSelection: view.ReadUInt32(16)
                );
                var binary = file.Slice(
                    checked(param + parameters.BinaryOffset),
                    parameters.BinarySize
                );
                int offset = parameters.Kind switch
                {
                    3 => 48,
                    5 => 64,
                    6 => 288,
                    7 => 96,
                    14 => 32,
                    _ => -1,
                };
                return sound with
                {
                    Parameters = parameters,
                    Binary = binary.Data,
                    Attenuation =
                        offset >= 0 && binary.Length >= offset + 28
                            ? new SoundAttenuation(
                                binary.ReadSingle(offset),
                                binary.ReadSingle(offset + 4),
                                binary.ReadSingle(offset + 20),
                                binary.ReadSingle(offset + 24)
                            )
                            : null,
                };
            }
            case LayerData.HelperObject helper:
            {
                int placement = row.Length >= 140 ? row.ReadInt32(136) : 0;
                LayerPlacement? transform = null;
                if (placement > 0)
                {
                    row.Check(placement, 56);
                    transform = new(
                        row.ReadVector3(placement),
                        row.ReadVector3(placement + 12),
                        row.ReadVector3(placement + 24),
                        row.ReadUInt32(placement + 36),
                        row.Rows(placement + 40, 4, 4, row.ReadUInt32)
                    );
                }
                LayerInstance? child = null;
                if (helper.NestedOffset != 0)
                {
                    if (helper.NestedOffset < 132 || depth >= 16)
                        throw new InvalidDataException("Invalid nested helper");
                    child = Parse(
                        file,
                        checked(start + helper.NestedOffset),
                        placement > 0 ? checked(start + placement) : end,
                        depth + 1
                    );
                }
                return helper with { Placement = transform, NestedInstance = child };
            }
            case LayerData.PopRange range:
                return range with
                {
                    Points = file.Rows(
                        checked(start + 52 + range.PositionsOffset),
                        range.PositionCount,
                        12,
                        file.ReadVector3
                    ),
                };
            case LayerData.ClientPath path:
                return path with
                {
                    Points = file.Rows(
                        checked(start + path.ControlPointsOffset),
                        path.PointCount,
                        16,
                        p => new PathPoint(
                            file.ReadVector3(p),
                            file.ReadUInt16(p + 12),
                            file.ReadByte(p + 14) != 0
                        )
                    ),
                };
            default:
                return data;
        }
    }

    private static LayerData? ReadPayload(
        LayerKind kind,
        AssetBuffer view,
        AssetBuffer file,
        int start
    )
    {
        string Path(int offset)
        {
            int relative = view.ReadInt32(offset);
            return relative == 0 ? "" : file.Text(checked(start + relative));
        }
        // Older SCN1 BG parts use 32-bit collision words and lack the two trailing floats.
        if (kind == LayerKind.BgPart && view.Length is 28 or 32)
            return new LayerData.BgPart(
                Path(0),
                Path(4),
                view.ReadInt32(8),
                view.ReadUInt32(12),
                view.ReadUInt32(16),
                view.ReadInt32(20),
                view.ReadByte(24) != 0,
                view.ReadByte(25),
                view.ReadByte(26),
                null,
                null
            )
            {
                ShortLayout = true,
            };
        int required = kind switch
        {
            LayerKind.BgPart => 44,
            LayerKind.Light => 43,
            LayerKind.Vfx => 40,
            LayerKind.PositionMarker => 12,
            LayerKind.SharedGroup => 44,
            LayerKind.Sound => 8,
            LayerKind.HelperObject => 84,
            LayerKind.EventNpc => 40,
            LayerKind.Character => 28,
            LayerKind.Aetheryte => 12,
            LayerKind.EnvSpace => 36,
            LayerKind.Treasure => 4,
            LayerKind.Weapon => 9,
            LayerKind.PopRange => 16,
            LayerKind.ExitRange => 36,
            LayerKind.MapRange => 58,
            LayerKind.EventObject => 9,
            LayerKind.EnvLocation => 8,
            LayerKind.EventRange => 12,
            LayerKind.QuestMarker => 8,
            LayerKind.CollisionBox => 36,
            LayerKind.DoorRange => 12,
            LayerKind.LineVfx => 4,
            LayerKind.ClientPath => 8,
            LayerKind.TargetMarker => 8,
            LayerKind.ChairMarker => 4,
            LayerKind.ClickableRange => 12,
            LayerKind.PrefetchRange => 16,
            LayerKind.FateRange => 16,
            LayerKind.Decal => 12,
            LayerKind.CullingBox => 4,
            LayerKind.BattleNpc => 4,
            LayerKind.Gathering => 4,
            _ => 0,
        };
        view.Check(0, required);
        return kind switch
        {
            LayerKind.BgPart => new LayerData.BgPart(
                AssetPath: Path(0),
                CollisionAssetPath: Path(4),
                Collision: view.ReadInt32(8),
                CollisionMaterialMask: view.ReadUInt32(12) | ((ulong)view.ReadUInt32(20) << 32),
                CollisionMaterialId: view.ReadUInt32(16) | ((ulong)view.ReadUInt32(24) << 32),
                CollisionConfig: view.ReadInt32(28),
                Visible: view.ReadByte(32) != 0,
                WorldLightShadowMode: view.ReadByte(33),
                ObjectLightShadowMode: view.ReadByte(34),
                FadeOutDistance: view.ReadSingle(36),
                BoundingSphereSize: view.ReadSingle(40)
            ),
            LayerKind.Light => new LayerData.Light(
                Kind: view.ReadInt32(0),
                Attenuation: view.ReadSingle(4),
                Range: view.ReadSingle(8),
                PointLightKind: view.ReadInt32(12),
                AttenuationConeCoefficient: view.ReadSingle(16),
                SpotAngle: view.ReadSingle(20),
                TexturePath: Path(24),
                ColourRed: view.ReadByte(28),
                ColourGreen: view.ReadByte(29),
                ColourBlue: view.ReadByte(30),
                ColourAlpha: view.ReadByte(31),
                ColourIntensity: view.ReadSingle(32),
                Unknown36: view.ReadUInt32(36),
                SpecularHighlights: view.ReadByte(40) != 0,
                BgPartShadows: view.ReadByte(41) != 0,
                CharacterShadows: view.ReadByte(42) != 0
            ),
            LayerKind.Vfx => new LayerData.Vfx(
                AssetPath: Path(0),
                SoftParticleFadeRange: view.ReadSingle(4),
                Unknown8: view.ReadUInt32(8),
                ColourRed: view.ReadByte(12),
                ColourGreen: view.ReadByte(13),
                ColourBlue: view.ReadByte(14),
                ColourAlpha: view.ReadByte(15),
                AutoPlay: view.ReadByte(16) != 0,
                NoFarClip: view.ReadByte(17) != 0,
                FadeNear0: view.ReadSingle(20),
                FadeNear1: view.ReadSingle(24),
                FadeFar0: view.ReadSingle(28),
                FadeFar1: view.ReadSingle(32),
                ZCorrect: view.ReadSingle(36)
            ),
            LayerKind.PositionMarker => new LayerData.PositionMarker(
                Kind: view.ReadInt32(0),
                CommentJpOffset: view.ReadUInt32(4),
                CommentEnOffset: view.ReadUInt32(8)
            ),
            LayerKind.SharedGroup => new LayerData.SharedGroup(
                AssetPath: Path(0),
                InitialDoorState: (DoorState)view.ReadInt32(4),
                OverridesOffset: view.ReadInt32(8),
                OverrideCount: view.ReadInt32(12),
                InitialRotationState: view.ReadInt32(16),
                RandomTimelineAutoPlay: view.ReadByte(20) != 0,
                RandomTimelineLoopPlayback: view.ReadByte(21) != 0,
                CollisionControllableWithoutEventObject: view.ReadByte(22) != 0,
                BoundClientPathInstanceId: view.ReadUInt32(24),
                MovePathOffset: view.ReadInt32(28),
                InitialTransformState: view.ReadInt32(36),
                InitialColourState: view.ReadInt32(40)
            ),
            LayerKind.Sound => new LayerData.Sound(
                ParametersOffset: view.ReadInt32(0),
                AssetPath: Path(4)
            ),
            LayerKind.HelperObject => new LayerData.HelperObject(
                Unknown1: view.ReadByte(0) != 0,
                Kind: view.ReadUInt32(4),
                Unknown2: view.ReadByte(8) != 0,
                Height: view.ReadByte(9),
                NormalMode: view.ReadByte(10) != 0,
                PartyIndex: view.ReadByte(11),
                ObjectId: view.ReadUInt32(12),
                BaseId: view.ReadUInt32(16),
                ForcesBaseId: view.ReadByte(20) != 0,
                Unknown3: view.ReadByte(21),
                WeaponSkeletonId: view.ReadUInt16(22),
                WeaponPatternId: view.ReadUInt16(24),
                WeaponImageChangeId: view.ReadUInt16(26),
                WeaponStainingId: view.ReadUInt16(28),
                MemberIndex: view.ReadByte(30),
                RosterIndex: view.ReadByte(31),
                Unknown4: view.ReadSingle(32),
                NestedOffset: view.ReadInt32(36),
                Unknown50: view.ReadByte(40),
                Unknown51: view.ReadByte(41),
                Unknown52: view.ReadByte(42),
                Unknown53: view.ReadByte(43),
                Unknown60: view.ReadSingle(44),
                Unknown61: view.ReadSingle(48),
                Unknown62: view.ReadSingle(52),
                Unknown63: view.ReadSingle(56),
                Unknown64: view.ReadSingle(60),
                Unknown65: view.ReadSingle(64),
                Unknown66: view.ReadSingle(68),
                Unknown67: view.ReadSingle(72),
                Unknown68: view.ReadSingle(76),
                Unknown70: view.ReadByte(80),
                Unknown71: view.ReadByte(81),
                Unknown72: view.ReadByte(82),
                Unknown73: view.ReadByte(83)
            ),
            LayerKind.EventNpc => new LayerData.EventNpc(
                CharacterObjectBaseId: view.ReadUInt32(0),
                CharacterUnknown0: view.ReadUInt32(4),
                CharacterUnknown1: view.ReadUInt32(8),
                CharacterUnknown2: view.ReadUInt32(12),
                CharacterUnknown3: view.ReadUInt32(16),
                CharacterUnknown4: view.ReadUInt32(20),
                CharacterUnknown5: view.ReadUInt32(24),
                Unknown0: view.ReadUInt32(28),
                Unknown1: view.ReadUInt32(32),
                Unknown2: view.ReadUInt32(36)
            ),
            LayerKind.Character => new LayerData.Character(
                ObjectBaseId: view.ReadUInt32(0),
                Unknown0: view.ReadUInt32(4),
                Unknown1: view.ReadUInt32(8),
                Unknown2: view.ReadUInt32(12),
                Unknown3: view.ReadUInt32(16),
                Unknown4: view.ReadUInt32(20),
                Unknown5: view.ReadUInt32(24)
            ),
            LayerKind.Aetheryte => new LayerData.Aetheryte(
                ObjectBaseId: view.ReadUInt32(0),
                BoundInstanceId: view.ReadUInt32(4),
                Unknown: view.ReadUInt32(8)
            ),
            LayerKind.EnvSpace => new LayerData.EnvSpace(
                AssetPath: Path(0),
                BoundInstanceId: view.ReadUInt32(4),
                Shape: view.ReadInt32(8),
                EnvMapShootingPoint: view.ReadByte(12) != 0,
                Priority: view.ReadByte(13),
                EffectiveRange: view.ReadSingle(16),
                InterpolationTime: view.ReadInt32(20),
                Reverb: view.ReadSingle(24),
                Filter: view.ReadSingle(28),
                SoundAssetPath: Path(32)
            ),
            LayerKind.Treasure => new LayerData.Treasure(ObjectBaseId: view.ReadUInt32(0)),
            LayerKind.Weapon => new LayerData.Weapon(
                ModelSkeletonId: view.ReadUInt16(0),
                ModelPatternId: view.ReadUInt16(2),
                ModelImageChangeId: view.ReadUInt16(4),
                ModelStainingId: view.ReadUInt16(6),
                Visible: view.ReadByte(8) != 0
            ),
            LayerKind.PopRange => new LayerData.PopRange(
                Kind: view.ReadInt32(0),
                PositionsOffset: view.ReadInt32(4),
                PositionCount: view.ReadInt32(8),
                InnerRadiusRatio: view.ReadSingle(12)
            ),
            LayerKind.ExitRange => new LayerData.ExitRange(
                TriggerShape: view.ReadUInt32(0),
                TriggerPriority: view.ReadInt16(4),
                TriggerEnabled: view.ReadByte(6) != 0,
                Kind: view.ReadInt32(12),
                ZoneId: view.ReadUInt16(16),
                TerritoryTypeId: view.ReadUInt16(18),
                Index: view.ReadInt32(20),
                DestinationInstanceId: view.ReadUInt32(24),
                ReturnInstanceId: view.ReadUInt32(28),
                PlayerRunningDirection: view.ReadSingle(32)
            ),
            LayerKind.MapRange => new LayerData.MapRange(
                TriggerShape: view.ReadUInt32(0),
                TriggerPriority: view.ReadInt16(4),
                TriggerEnabled: view.ReadByte(6) != 0,
                Map: view.ReadUInt32(12),
                PlaceNameBlock: view.ReadUInt32(16),
                PlaceNameSpot: view.ReadUInt32(20),
                Weather: view.ReadUInt32(24),
                Bgm: view.ReadUInt32(28),
                HousingBlockId: view.ReadByte(42),
                RestBonusEffective: view.ReadByte(43) != 0,
                DiscoveryId: view.ReadByte(44),
                MapEnabled: view.ReadByte(45) != 0,
                PlaceNameEnabled: view.ReadByte(46) != 0,
                DiscoveryEnabled: view.ReadByte(47) != 0,
                BgmEnabled: view.ReadByte(48) != 0,
                WeatherEnabled: view.ReadByte(49) != 0,
                RestBonusEnabled: view.ReadByte(50) != 0,
                BgmPlayZoneInOnly: view.ReadByte(51) != 0,
                LiftEnabled: view.ReadByte(52) != 0,
                HousingEnabled: view.ReadByte(53) != 0,
                LogFlyingHeightMaxErr: view.ReadByte(54) != 0,
                MountsAndOrnamentsDisabled: view.ReadByte(56) != 0,
                LalafellOnly: view.ReadByte(57) != 0
            ),
            LayerKind.EventObject => new LayerData.EventObject(
                ObjectBaseId: view.ReadUInt32(0),
                BoundInstanceId: view.ReadUInt32(4),
                Unknown: view.ReadByte(8)
            ),
            LayerKind.EnvLocation => new LayerData.EnvLocation(
                AmbientLightAssetPath: Path(0),
                EnvMapAssetPath: Path(4)
            ),
            LayerKind.EventRange => new LayerData.EventRange(
                Shape: view.ReadUInt32(0),
                Priority: view.ReadInt16(4),
                Enabled: view.ReadByte(6) != 0
            ),
            LayerKind.QuestMarker => new LayerData.QuestMarker(
                Unknown0: view.ReadUInt32(0),
                Unknown1: view.ReadUInt32(4)
            ),
            LayerKind.CollisionBox => new LayerData.CollisionBox(
                TriggerShape: view.ReadUInt32(0),
                TriggerPriority: view.ReadInt16(4),
                TriggerEnabled: view.ReadByte(6) != 0,
                CollisionMaterialMask: view.ReadUInt32(12) | ((ulong)view.ReadUInt32(20) << 32),
                CollisionMaterialId: view.ReadUInt32(16) | ((ulong)view.ReadUInt32(24) << 32),
                LayerMask: view.ReadByte(28),
                CollisionAssetPath: Path(32)
            ),
            LayerKind.DoorRange => new LayerData.DoorRange(
                Shape: view.ReadUInt32(0),
                Priority: view.ReadInt16(4),
                Enabled: view.ReadByte(6) != 0
            ),
            LayerKind.LineVfx => new LayerData.LineVfx(Style: view.ReadInt32(0)),
            LayerKind.ClientPath => new LayerData.ClientPath(
                ControlPointsOffset: view.ReadInt32(0),
                PointCount: view.ReadInt32(4)
            ),
            LayerKind.TargetMarker => new LayerData.TargetMarker(
                NameplateOffsetY: view.ReadSingle(0),
                Kind: view.ReadInt32(4)
            ),
            LayerKind.ChairMarker => new LayerData.ChairMarker(
                Left: view.ReadByte(0) != 0,
                Right: view.ReadByte(1) != 0,
                Back: view.ReadByte(2) != 0,
                Kind: view.ReadByte(3)
            ),
            LayerKind.ClickableRange => new LayerData.ClickableRange(
                Shape: view.ReadUInt32(0),
                Priority: view.ReadInt16(4),
                Enabled: view.ReadByte(6) != 0
            ),
            LayerKind.PrefetchRange => new LayerData.PrefetchRange(
                TriggerShape: view.ReadUInt32(0),
                TriggerPriority: view.ReadInt16(4),
                TriggerEnabled: view.ReadByte(6) != 0,
                BoundInstanceId: view.ReadUInt32(12)
            ),
            LayerKind.FateRange => new LayerData.FateRange(
                TriggerShape: view.ReadUInt32(0),
                TriggerPriority: view.ReadInt16(4),
                TriggerEnabled: view.ReadByte(6) != 0,
                FateLayoutLabelId: view.ReadUInt32(12)
            ),
            LayerKind.Decal => new LayerData.Decal(
                DiffusePath: Path(0),
                NormalPath: Path(4),
                SpecularPath: Path(8)
            ),
            LayerKind.CullingBox => new LayerData.CullingBox(Unknown: view.ReadUInt32(0)),
            LayerKind.BattleNpc => new LayerData.BattleNpc(BaseId: view.ReadUInt32(0)),
            LayerKind.Gathering => new LayerData.Gathering(BaseId: view.ReadUInt32(0)),
            _ => null,
        };
    }
}

public sealed record SceneTimeline(
    int Id,
    string Kind,
    bool AutoPlay,
    bool Loop,
    (int Actor, int Instance)[] Bindings,
    TmbFile Timeline
)
{
    public static SceneTimeline[] Read(ReadOnlyMemory<byte> data)
    {
        var reader = new AssetBuffer(data);
        int body = reader.LayerSection().Body;
        if (reader.ReadInt32(body + 16) == 0)
            return [];
        int list = body + reader.ReadInt32(body + 16);
        return reader.Rows(
            list + reader.ReadInt32(list),
            reader.ReadInt32(list + 4),
            44,
            offset =>
            {
                int start = offset + reader.ReadInt32(offset + 20);
                return new SceneTimeline(
                    reader.ReadInt32(offset),
                    reader.Text(offset + reader.ReadInt32(offset + 4)),
                    reader.ReadByte(offset + 32) != 0,
                    reader.ReadByte(offset + 33) != 0,
                    reader.Rows(
                        offset + reader.ReadInt32(offset + 8),
                        reader.ReadInt32(offset + 12),
                        8,
                        recordOffset =>
                            (reader.ReadInt32(recordOffset), reader.ReadInt32(recordOffset + 4))
                    ),
                    new TmbFile(reader.Slice(start, reader.ReadInt32(start + 4)))
                );
            }
        );
    }
}

public readonly record struct LayerEmission(
    Vector4 Color,
    bool AutoPlay,
    int Kind,
    float Range,
    float Intensity
)
{
    public static LayerEmission From(LayerData.Light light) =>
        new(
            new Vector4(light.ColourRed, light.ColourGreen, light.ColourBlue, light.ColourAlpha)
                / 255,
            false,
            light.Kind,
            light.Range,
            light.ColourIntensity
        );

    public static LayerEmission From(LayerData.Vfx effect) =>
        new(
            new Vector4(effect.ColourRed, effect.ColourGreen, effect.ColourBlue, effect.ColourAlpha)
                / 255,
            effect.AutoPlay,
            0,
            0,
            0
        );
}
