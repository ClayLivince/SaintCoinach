// Layouts adapted from ironworks layer/instance.rs (see licenses/ironworks.txt).
#nullable enable
using System;
using System.Numerics;

namespace SaintCoinach.Inspection;

public enum DoorState
{
    Unspecified,
    Auto,
    Open,
    Closed,
}

public enum LayerKind
{
    BgPart = 1,
    Light = 3,
    Vfx = 4,
    PositionMarker = 5,
    SharedGroup = 6,
    Sound = 7,
    HelperObject = 15,
    EventNpc = 8,
    Character = 11,
    Aetheryte = 12,
    EnvSpace = 13,
    Treasure = 16,
    Weapon = 39,
    PopRange = 40,
    ExitRange = 41,
    MapRange = 43,
    EventObject = 45,
    EnvLocation = 47,
    EventRange = 49,
    QuestMarker = 51,
    CollisionBox = 57,
    DoorRange = 58,
    LineVfx = 59,
    ClientPath = 65,
    TargetMarker = 68,
    ChairMarker = 69,
    ClickableRange = 70,
    PrefetchRange = 71,
    FateRange = 72,
    Decal = 83,
    CullingBox = 90,
    BattleNpc = 9,
    Gathering = 14,
}

public interface ILayerAsset
{
    string AssetPath { get; }
}

public sealed record LayerPlacement(
    Vector3 Position,
    Vector3 Rotation,
    Vector3 Scale,
    uint Flags,
    uint[] Unknown
);

public readonly record struct PathPoint(Vector3 Position, ushort Id, bool Enabled);

public sealed record SoundAttenuation(
    float InnerRadius,
    float OuterRadius,
    float VolumeA,
    float VolumeB
);

public abstract record LayerData
{
    public sealed record BgPart(
        string AssetPath,
        string CollisionAssetPath,
        int Collision,
        ulong CollisionMaterialMask,
        ulong CollisionMaterialId,
        int CollisionConfig,
        bool Visible,
        byte WorldLightShadowMode,
        byte ObjectLightShadowMode,
        float? FadeOutDistance,
        float? BoundingSphereSize
    ) : LayerData, ILayerAsset
    {
        public bool ShortLayout { get; init; }
    }

    public sealed record Light(
        int Kind,
        float Attenuation,
        float Range,
        int PointLightKind,
        float AttenuationConeCoefficient,
        float SpotAngle,
        string TexturePath,
        byte ColourRed,
        byte ColourGreen,
        byte ColourBlue,
        byte ColourAlpha,
        float ColourIntensity,
        uint Unknown36,
        bool SpecularHighlights,
        bool BgPartShadows,
        bool CharacterShadows
    ) : LayerData;

    public sealed record Vfx(
        string AssetPath,
        float SoftParticleFadeRange,
        uint Unknown8,
        byte ColourRed,
        byte ColourGreen,
        byte ColourBlue,
        byte ColourAlpha,
        bool AutoPlay,
        bool NoFarClip,
        float FadeNear0,
        float FadeNear1,
        float FadeFar0,
        float FadeFar1,
        float ZCorrect
    ) : LayerData, ILayerAsset;

    public sealed record PositionMarker(int Kind, uint CommentJpOffset, uint CommentEnOffset)
        : LayerData;

    public sealed record SharedGroup(
        string AssetPath,
        DoorState InitialDoorState,
        int OverridesOffset,
        int OverrideCount,
        int InitialRotationState,
        bool RandomTimelineAutoPlay,
        bool RandomTimelineLoopPlayback,
        bool CollisionControllableWithoutEventObject,
        uint BoundClientPathInstanceId,
        int MovePathOffset,
        int InitialTransformState,
        int InitialColourState
    ) : LayerData, ILayerAsset
    {
        public ReadOnlyMemory<byte> OverrideData { get; init; }
        public LayerData.MovePath? Movement { get; init; }
    }

    public sealed record Sound(int ParametersOffset, string AssetPath) : LayerData, ILayerAsset
    {
        public SoundParameters? Parameters { get; init; }
        public ReadOnlyMemory<byte> Binary { get; init; }
        public SoundAttenuation? Attenuation { get; init; }
    }

    public sealed record HelperObject(
        bool Unknown1,
        uint Kind,
        bool Unknown2,
        byte Height,
        bool NormalMode,
        byte PartyIndex,
        uint ObjectId,
        uint BaseId,
        bool ForcesBaseId,
        byte Unknown3,
        ushort WeaponSkeletonId,
        ushort WeaponPatternId,
        ushort WeaponImageChangeId,
        ushort WeaponStainingId,
        byte MemberIndex,
        byte RosterIndex,
        float Unknown4,
        int NestedOffset,
        byte Unknown50,
        byte Unknown51,
        byte Unknown52,
        byte Unknown53,
        float Unknown60,
        float Unknown61,
        float Unknown62,
        float Unknown63,
        float Unknown64,
        float Unknown65,
        float Unknown66,
        float Unknown67,
        float Unknown68,
        byte Unknown70,
        byte Unknown71,
        byte Unknown72,
        byte Unknown73
    ) : LayerData
    {
        public LayerPlacement? Placement { get; init; }
        public LayerInstance? NestedInstance { get; init; }
    }

    public sealed record EventNpc(
        uint CharacterObjectBaseId,
        uint CharacterUnknown0,
        uint CharacterUnknown1,
        uint CharacterUnknown2,
        uint CharacterUnknown3,
        uint CharacterUnknown4,
        uint CharacterUnknown5,
        uint Unknown0,
        uint Unknown1,
        uint Unknown2
    ) : LayerData;

    public sealed record Character(
        uint ObjectBaseId,
        uint Unknown0,
        uint Unknown1,
        uint Unknown2,
        uint Unknown3,
        uint Unknown4,
        uint Unknown5
    ) : LayerData;

    public sealed record Aetheryte(uint ObjectBaseId, uint BoundInstanceId, uint Unknown)
        : LayerData;

    public sealed record EnvSpace(
        string AssetPath,
        uint BoundInstanceId,
        int Shape,
        bool EnvMapShootingPoint,
        byte Priority,
        float EffectiveRange,
        int InterpolationTime,
        float Reverb,
        float Filter,
        string SoundAssetPath
    ) : LayerData, ILayerAsset;

    public sealed record Treasure(uint ObjectBaseId) : LayerData;

    public sealed record Weapon(
        ushort ModelSkeletonId,
        ushort ModelPatternId,
        ushort ModelImageChangeId,
        ushort ModelStainingId,
        bool Visible
    ) : LayerData;

    public sealed record PopRange(
        int Kind,
        int PositionsOffset,
        int PositionCount,
        float InnerRadiusRatio
    ) : LayerData
    {
        public Vector3[] Points { get; init; } = [];
    }

    public sealed record ExitRange(
        uint TriggerShape,
        short TriggerPriority,
        bool TriggerEnabled,
        int Kind,
        ushort ZoneId,
        ushort TerritoryTypeId,
        int Index,
        uint DestinationInstanceId,
        uint ReturnInstanceId,
        float PlayerRunningDirection
    ) : LayerData;

    public sealed record MapRange(
        uint TriggerShape,
        short TriggerPriority,
        bool TriggerEnabled,
        uint Map,
        uint PlaceNameBlock,
        uint PlaceNameSpot,
        uint Weather,
        uint Bgm,
        byte HousingBlockId,
        bool RestBonusEffective,
        byte DiscoveryId,
        bool MapEnabled,
        bool PlaceNameEnabled,
        bool DiscoveryEnabled,
        bool BgmEnabled,
        bool WeatherEnabled,
        bool RestBonusEnabled,
        bool BgmPlayZoneInOnly,
        bool LiftEnabled,
        bool HousingEnabled,
        bool LogFlyingHeightMaxErr,
        bool MountsAndOrnamentsDisabled,
        bool LalafellOnly
    ) : LayerData;

    public sealed record EventObject(uint ObjectBaseId, uint BoundInstanceId, byte Unknown)
        : LayerData;

    public sealed record EnvLocation(string AmbientLightAssetPath, string EnvMapAssetPath)
        : LayerData;

    public sealed record EventRange(uint Shape, short Priority, bool Enabled) : LayerData;

    public sealed record QuestMarker(uint Unknown0, uint Unknown1) : LayerData;

    public sealed record CollisionBox(
        uint TriggerShape,
        short TriggerPriority,
        bool TriggerEnabled,
        ulong CollisionMaterialMask,
        ulong CollisionMaterialId,
        byte LayerMask,
        string CollisionAssetPath
    ) : LayerData;

    public sealed record DoorRange(uint Shape, short Priority, bool Enabled) : LayerData;

    public sealed record LineVfx(int Style) : LayerData;

    public sealed record ClientPath(int ControlPointsOffset, int PointCount) : LayerData
    {
        public PathPoint[] Points { get; init; } = [];
    }

    public sealed record TargetMarker(float NameplateOffsetY, int Kind) : LayerData;

    public sealed record ChairMarker(bool Left, bool Right, bool Back, byte Kind) : LayerData;

    public sealed record ClickableRange(uint Shape, short Priority, bool Enabled) : LayerData;

    public sealed record PrefetchRange(
        uint TriggerShape,
        short TriggerPriority,
        bool TriggerEnabled,
        uint BoundInstanceId
    ) : LayerData;

    public sealed record FateRange(
        uint TriggerShape,
        short TriggerPriority,
        bool TriggerEnabled,
        uint FateLayoutLabelId
    ) : LayerData;

    public sealed record Decal(string DiffusePath, string NormalPath, string SpecularPath)
        : LayerData;

    public sealed record CullingBox(uint Unknown) : LayerData;

    public sealed record BattleNpc(uint BaseId) : LayerData;

    public sealed record Gathering(uint BaseId) : LayerData;

    public sealed record MovePath(
        int Mode,
        bool AutoPlay,
        ushort Time,
        bool LoopPlayback,
        bool Reverse,
        int Rotation,
        ushort AccelerateTime,
        ushort DecelerateTime,
        float VerticalSwingRange0,
        float VerticalSwingRange1,
        float HorizontalSwingRange0,
        float HorizontalSwingRange1,
        float SwingMoveSpeedRange0,
        float SwingMoveSpeedRange1,
        float SwingRotation0,
        float SwingRotation1,
        float SwingRotationSpeedRange0,
        float SwingRotationSpeedRange1
    ) : LayerData;

    public sealed record SoundParameters(
        int Kind,
        bool AutoPlay,
        bool NoFarClip,
        int BinaryOffset,
        int BinarySize,
        uint PointSelection
    ) : LayerData;
}
