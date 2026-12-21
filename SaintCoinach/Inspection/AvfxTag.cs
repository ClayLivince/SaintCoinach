// AVFX identifiers and enum values cross-checked with VFXEditor (licenses/VFXEditor.txt).
namespace SaintCoinach.Inspection;

public enum AvfxBlendMode
{
    Alpha = 0,
    Multiply = 1,
    Add = 2,
    Subtract = 3,
    Screen = 4,
    Reverse = 5,
    Minimum = 6,
    Maximum = 7,
    Opaque = 8,
}

public enum AvfxParticleKind
{
    Parameter = 0,
    Powder = 1,
    Windmill = 2,
    Line = 3,
    Laser = 4,
    Model = 5,
    Polyline = 6,
    Reserved = 7,
    Quad = 8,
    Polygon = 9,
    Decal = 10,
    DecalRing = 11,
    Disc = 12,
    LightModel = 13,
    ModelSkin = 14,
    Dissolve = 15,
}

public enum AvfxEmitterKind
{
    Point = 0,
    Cone = 1,
    ConeModel = 2,
    SphereModel = 3,
    CylinderModel = 4,
    Model = 5,
}

public enum AvfxEffectorKind
{
    PointLight = 0,
    DirectionalLight = 1,
    Reserved = 2,
    ChromaticAberration = 3,
    GaussianBlur = 4,
    DirectionalBlur = 5,
    VariableCameraQuake = 6,
    RadialBlur = 7,
    BlackHole = 8,
    CameraQuake = 9,
}

[System.Flags]
internal enum AvfxGeneration
{
    RandomToVertex = 0,
    Ordered = 1,
    OnSurface = 2,
    ExcludePoles = 4,
}

// Names use the owning block's meaning. Identical wire tags can have different meanings:
// VRX is random velocity in an emitter and angular velocity in a particle.
// The on-disk identifiers are reversed ASCII, padded with trailing zeroes.
// Numeric keys preserve unknown tags and avoid allocating strings for every block.
public enum AvfxTag : uint
{
    AirResistance = 0x00415273, // ARs
    AirResistanceRandom = 0x41527352, // ARsR
    Alpha = 0x00000041, // A
    Angle = 0x00416E67, // Ang
    AngleX = 0x00416E58, // AnX
    AngleY = 0x00416E59, // AnY
    AngleZ = 0x00416E5A, // AnZ
    AxisConnection = 0x00414354, // ACT
    AxisX = 0x00000058, // X
    AxisY = 0x00000059, // Y
    AxisZ = 0x0000005A, // Z
    BeginColor = 0x436F6C42, // ColB
    BiasZmaxDistance = 0x5A424D64, // ZBMd
    BiasZmaxScale = 0x5A424D73, // ZBMs
    BindPointId = 0x42504944, // BPID
    BindPointType = 0x00425054, // BPT
    BindTargetPointType = 0x42505450, // BPTP
    Binder = 0x42696E64, // Bind
    BinderRotationType = 0x526F5470, // RoTp
    BinderVariant = 0x426E5672, // BnVr
    BlockNum = 0x426C6B4E, // BlkN
    Brightness = 0x00427269, // Bri
    CanBeClippedOut = 0x62434243, // bCBC
    CarryOverFactor = 0x00434F46, // COF
    CenterColor = 0x436F6C43, // ColC
    ChildEmitters = 0x4974456D, // ItEm
    ChildParticles = 0x49745072, // ItPr
    Clip = 0x436C6970, // Clip
    ClipBoxEnabled = 0x6243756C, // bCul
    ClipBoxSizeX = 0x43425378, // CBSx
    ClipBoxSizeY = 0x43425379, // CBSy
    ClipBoxSizeZ = 0x4342537A, // CBSz
    ClipBoxX = 0x43425078, // CBPx
    ClipBoxY = 0x43425079, // CBPy
    ClipBoxZ = 0x4342507A, // CBPz
    Color = 0x00436F6C, // Col
    ColorTexture1 = 0x00544331, // TC1
    ColorTexture2 = 0x00544332, // TC2
    ColorTexture3 = 0x00544333, // TC3
    ColorTexture4 = 0x00544334, // TC4
    ColorToAlpha = 0x62433241, // bC2A
    Colors = 0x436F6C73, // Cols
    CoordinateOrder = 0x43434F54, // CCOT
    Count = 0x00436E74, // Cnt
    CreateAreaX = 0x43724158, // CrAX
    CreateAreaY = 0x43724159, // CrAY
    CreateAreaZ = 0x4372415A, // CrAZ
    CreateCount = 0x43436E74, // CCnt
    CreateIntervalCount = 0x43724943, // CrIC
    CreateIntervalLife = 0x4372494C, // CrIL
    CreateIntervalRandom = 0x43724952, // CrIR
    CreateLifeRandom = 0x43724C52, // CrLR
    CreateNewAfterDelete = 0x6243724E, // bCrN
    CreateProbability = 0x43725072, // CrPr
    CreationInterval = 0x00437249, // CrI
    Data = 0x44617461, // Data
    DepthOffset = 0x44704F66, // DpOf
    DepthOffsetType = 0x444F5479, // DOTy
    DirectionalLightSourceType = 0x444C5354, // DLST
    DiscWidth = 0x00574944, // WID
    DiscWidthBegin = 0x00005742, // WB
    DiscWidthEnd = 0x00005745, // WE
    DistortUv1 = 0x00625431, // bT1
    DistortUv2 = 0x00625432, // bT2
    DistortUv3 = 0x00625433, // bT3
    DistortUv4 = 0x00625434, // bT4
    DistortionPower = 0x44506F77, // DPow
    DistortionTexture = 0x00005444, // TD
    DivideX = 0x44697658, // DivX
    DivideY = 0x44697659, // DivY
    DrawLayerType = 0x44774C79, // DwLy
    DrawModeType = 0x00524D54, // RMT
    DrawOrderType = 0x44774F54, // DwOT
    DrawPriority = 0x44775072, // DwPr
    DrawVertices = 0x56447277, // VDrw
    Effector = 0x45666374, // Efct
    EffectorIndex = 0x45664E6F, // EfNo
    EffectorType = 0x45665654, // EfVT
    EmissionVertices = 0x56456D74, // VEmt
    Emitter = 0x456D6974, // Emit
    EmitterCreateCount = 0x00437243, // CrC
    EmitterIndex = 0x456D4E6F, // EmNo
    EmitterRotationOrder = 0x00524F54, // ROT
    EmitterType = 0x00455654, // EVT
    EnableSuffix = 0x00000065, // e
    Enabled = 0x62456E61, // bEna
    EndColor = 0x436F6C45, // ColE
    EndCommand = 0x454E4420, // END
    EndTime = 0x4564546D, // EdTm
    FadeIn = 0x46414449, // FADI
    FadeX = 0x00414658, // AFX
    FadeY = 0x00414659, // AFY
    FadeZ = 0x0041465A, // AFZ
    FarClipBegin = 0x00464342, // FCB
    FarClipEnd = 0x00464345, // FCE
    FollowingTargetOrientation = 0x6246544F, // bFTO
    Frames = 0x46726D73, // Frms
    GenerateDelay = 0x47656E44, // GenD
    GenerateDelayByOne = 0x00624744, // bGD
    GenerateMethodType = 0x47654D54, // GeMT
    GlobalFogEnabled = 0x62474645, // bGFE
    GlobalFogInfluence = 0x4746494D, // GFIM
    Gravity = 0x00477261, // Gra
    GravityRandom = 0x47726152, // GraR
    HeightBeginInner = 0x00484249, // HBI
    HeightBeginOuter = 0x0048424F, // HBO
    HeightEndInner = 0x00484549, // HEI
    HeightEndOuter = 0x0048454F, // HEO
    InSuffix = 0x00000069, // i
    InfluenceCoordPos = 0x49436250, // ICbP
    InfluenceCoordRot = 0x49436252, // ICbR
    InfluenceCoordScale = 0x49436253, // ICbS
    InheritParentLife = 0x4950624C, // IPbL
    InheritParentVelocity = 0x49506256, // IPbV
    InjectionAngle = 0x00496A41, // IjA
    InjectionAngleX = 0x00494158, // IAX
    InjectionAngleY = 0x00494159, // IAY
    InjectionAngleZ = 0x0049415A, // IAZ
    InjectionDirectionType = 0x53494454, // SIDT
    InjectionModelIndex = 0x494A4D4E, // IJMN
    InjectionPositionType = 0x53495054, // SIPT
    InjectionRadialDir0 = 0x49524430, // IRD0
    InjectionRadialDir1 = 0x49524431, // IRD1
    InjectionSpeed = 0x00496A53, // IjS
    InnerEdgeColor = 0x00434549, // CEI
    InnerSize = 0x00496E53, // InS
    IsAllStopOnHide = 0x62415348, // bASH
    IsCameraSpace = 0x62436D53, // bCmS
    IsClipOwnSetting = 0x624F5374, // bOSt
    IsDelayFastParticle = 0x62444650, // bDFP
    IsDepthTest = 0x44734474, // DsDt
    IsDepthWrite = 0x44734477, // DsDw
    IsFitGround = 0x00624647, // bFG
    IsFullEnvLight = 0x6246454C, // bFEL
    Item = 0x4974656D, // Item
    ItemBinderIndex = 0x42644E6F, // BdNo
    Keys = 0x4B657973, // Keys
    Kill = 0x4B494C4C, // KILL
    LaserWidth = 0x00576474, // Wdt
    Length = 0x004C656E, // Len
    Life = 0x4C696665, // Life
    LineCreationType = 0x4C6E4354, // LnCT
    LineLengthMax = 0x4C4C6178, // LLax
    LineLengthMin = 0x4C4C696E, // LLin
    LineWidth = 0x00005764, // Wd
    LineWidthBegin = 0x00576442, // WdB
    LineWidthEnd = 0x00576445, // WdE
    LinkCreateCount = 0x4372436E, // CrCn
    LinkEnabled = 0x62456E62, // bEnb
    LoopEnd = 0x4C704564, // LpEd
    LoopPointStart = 0x4C705374, // LpSt
    Model = 0x4D6F646C, // Modl
    ModelIndex = 0x4D644E6F, // MdNo
    ModelIndexLegacy = 0x004D4E4F, // MNO
    Name = 0x4E616D65, // Name
    NearClipBegin = 0x004E4342, // NCB
    NearClipEnd = 0x004E4345, // NCE
    FresnelPower = 0x00467243, // FrC
    NormalPower = 0x4E506F77, // NPow
    PaletteOffset = 0x504F6666, // POff
    PaletteBorder = 0x00544254, // TBT
    ReflectionPower = 0x52506F77, // RPow
    ReflectionRate = 0x52617465, // Rate
    NormalTexture = 0x0000544E, // TN
    NotBillboard = 0x624E7442, // bNtB
    OutSuffix = 0x0000006F, // o
    OuterEdgeColor = 0x0043454F, // CEO
    OuterSize = 0x004F7553, // OuS
    OverrideLife = 0x624F7672, // bOvr
    OverrideLifeRandom = 0x4F767252, // OvrR
    OverrideLifeValue = 0x4F767256, // OvrV
    PaletteTexture = 0x00005450, // TP
    ParentInfluenceColor = 0x5049436F, // PICo
    ParentInfluenceCoord = 0x50494364, // PICd
    Particle = 0x5074636C, // Ptcl
    ParticleRotationOrder = 0x526F4F54, // RoOT
    ParticleType = 0x50725654, // PrVT
    PartsCount = 0x50727443, // PrtC
    PointCount = 0x00506E43, // PnC
    PointLightsType1 = 0x504C3153, // PL1S
    PointLightsType2 = 0x504C3253, // PL2S
    Position = 0x00506F73, // Pos
    PostBehavior = 0x4276506F, // BvPo
    PreBehavior = 0x42765072, // BvPr
    Prop1 = 0x50727031, // Prp1
    Prop2 = 0x50727032, // Prp2
    PropGoal = 0x50727047, // PrpG
    PropStart = 0x50727053, // PrpS
    Radius = 0x00526164, // Rad
    RadiusBegin = 0x00005242, // RB
    RadiusEnd = 0x00005245, // RE
    Random = 0x52616E54, // RanT
    RandomAxisConnection = 0x41435452, // ACTR
    RandomRotationVelocityX = 0x56525852, // VRXR
    RandomRotationVelocityY = 0x56525952, // VRYR
    RandomRotationVelocityZ = 0x56525A52, // VRZR
    RandomSuffix = 0x00000052, // R
    RandomTrigger = 0x52545247, // RTRG
    RandomVelocityX = 0x00565258, // VRX
    RandomVelocityY = 0x00565259, // VRY
    RandomVelocityZ = 0x0056525A, // VRZ
    RandomX = 0x00005852, // XR
    RandomY = 0x00005952, // YR
    RandomZ = 0x00005A52, // ZR
    ReflectionTexture = 0x00005452, // TR
    Reset = 0x52455354, // REST
    RevisedValuesB = 0x00527642, // RvB
    RevisedValuesG = 0x00527647, // RvG
    RevisedValuesPosX = 0x52765078, // RvPx
    RevisedValuesPosY = 0x52765079, // RvPy
    RevisedValuesPosZ = 0x5276507A, // RvPz
    RevisedValuesR = 0x00527652, // RvR
    RevisedValuesRotX = 0x52765278, // RvRx
    RevisedValuesRotY = 0x52765279, // RvRy
    RevisedValuesRotZ = 0x5276527A, // RvRz
    RevisedValuesScaleX = 0x52765378, // RvSx
    RevisedValuesScaleY = 0x52765379, // RvSy
    RevisedValuesScaleZ = 0x5276537A, // RvSz
    Rgb = 0x00524742, // RGB
    Root = 0x41564658, // AVFX
    RotZAdd = 0x0052415A, // RAZ
    RotZBase = 0x0052425A, // RBZ
    RotZStart = 0x0052495A, // RIZ
    RotZVel = 0x0052565A, // RVZ
    Rotation = 0x00526F74, // Rot
    RotationAddPrefix = 0x00005241, // RA
    RotationBasePrefix = 0x00005242, // RB
    RotationDirectionBaseType = 0x52424454, // RBDT
    RotationStartPrefix = 0x00005249, // RI
    RotationVelocityPrefix = 0x00005256, // RV
    RotationVelocityX = 0x00565258, // VRX
    RotationVelocityY = 0x00565259, // VRY
    RotationVelocityZ = 0x0056525A, // VRZ
    Scale = 0x0053636C, // Scl
    ScaleAlpha = 0x53636C41, // SclA
    ScaleBlue = 0x53636C42, // SclB
    ScaleCurve = 0x00005343, // SC
    ScaleGreen = 0x53636C47, // SclG
    ScaleRandX0 = 0x53525830, // SRX0
    ScaleRandX1 = 0x53525831, // SRX1
    ScaleRandY0 = 0x53525930, // SRY0
    ScaleRandY1 = 0x53525931, // SRY1
    ScaleRandomLink = 0x6253524C, // bSRL
    ScaleRed = 0x53636C52, // SclR
    ScaleXEnd = 0x00534558, // SEX
    ScaleXStart = 0x00534258, // SBX
    ScaleYEnd = 0x00534559, // SEY
    ScaleYStart = 0x00534259, // SBY
    Scheduler = 0x53636864, // Schd
    Scroll = 0x00536372, // Scr
    SeparationStrength = 0x00435353, // CSS
    Simple = 0x536D706C, // Smpl
    SimpleAnimEnable = 0x62534374, // bSCt
    SimpleGravityPrefix = 0x00004347, // CG
    SimpleRetentionPrefix = 0x00004341, // CA
    SkipTransform = 0x00625453, // bTS
    SoftKeyOffset = 0x00534B4F, // SKO
    SoftParticleFadeRange = 0x53504652, // SPFR
    Sound = 0x53644E6D, // SdNm
    SphereRadius = 0x52616473, // Rads
    StartFrame = 0x53744672, // StFr
    StartTime = 0x5374546D, // StTm
    Strength = 0x00537472, // Str
    TargetIndex = 0x54677442, // TgtB
    Texture = 0x00546578, // Tex
    TextureBorderU = 0x54425554, // TBUT
    TextureBorderV = 0x54425654, // TBVT
    TextureCalculateAlpha = 0x54434154, // TCAT
    TextureCalculateColor = 0x54434354, // TCCT
    TextureIndex = 0x54784E6F, // TxNo
    TextureIndices = 0x544C7374, // TLst
    Timeline = 0x546D4C6E, // TmLn
    TimelineBinderIndex = 0x426E4E6F, // BnNo
    TimelineIndex = 0x546C4E6F, // TlNo
    Trigger = 0x54726772, // Trgr
    TriggerCommand = 0x54524720, // TRG
    UnlockLoopPoint = 0x554C4C50, // ULLP
    UseScreenCopy = 0x62555343, // bUSC
    UvCellU = 0x55764355, // UvCU
    UvCellV = 0x55764356, // UvCV
    UvInterval = 0x55764976, // UvIv
    UvLoopCount = 0x55764C43, // UvLC
    UvNoRandom = 0x55764E52, // UvNR
    UvReverse = 0x62525556, // bRUV
    UvSet = 0x55765374, // UvSt
    UvSetCount = 0x5576534E, // UvSN
    UvSetIndex = 0x5576534E, // UvSN
    ValRandom = 0x56616C52, // ValR
    Value = 0x0056616C, // Val
    VelMax = 0x564D6178, // VMax
    VelMin = 0x564D696E, // VMin
    Version = 0x00566572, // Ver
    VertexCount = 0x564E756D, // VNum
    VertexIndices = 0x56496478, // VIdx
    WidthCenter = 0x00576443, // WdC
    Id = 0x00004964, // Id
    SchedulerCount = 0x5363436E, // ScCn
    TimelineCount = 0x546C436E, // TlCn
    EmitterCount = 0x456D436E, // EmCn
    ParticleCount = 0x5072436E, // PrCn
    TextureCount = 0x5478436E, // TxCn
    ModelCount = 0x4D64436E, // MdCn
    EffectorCount = 0x4566436E, // EfCn
    BinderCount = 0x4264436E, // BdCn
}

internal static class AvfxTagExtensions
{
    // Only single-character suffixes are used by axis, fade and random channels.
    internal static AvfxTag WithSuffix(this AvfxTag tag, AvfxTag suffix) =>
        (AvfxTag)(((uint)tag << 8) | (byte)suffix);

    internal static string WireName(this AvfxTag tag)
    {
        System.Span<byte> buffer = stackalloc byte[4];
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32BigEndian(buffer, (uint)tag);
        return System.Text.Encoding.ASCII.GetString(buffer).TrimStart('\0');
    }
}
