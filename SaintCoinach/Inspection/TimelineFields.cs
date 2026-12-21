// Command layouts adapted from ironworks tmb/command.rs (see licenses/ironworks.txt).
#nullable enable
using System.Numerics;

namespace SaintCoinach.Inspection;

// A missing trailing field in an older client is different from a zero on disk.
// Unrecognized commands retain their original tag and bytes in TimelineItem.
public abstract record TimelineCommand
{
    public virtual int? DurationFrames => null;

    /// <summary>C002</summary>
    public sealed record NestedTimeline(int? Duration, int? Unknown1, int? Unknown2, string? Path)
        : TimelineCommand
    {
        public override int? DurationFrames => Duration;
    }

    /// <summary>C004</summary>
    public sealed record Camera(
        int? Duration,
        int? Unknown1,
        int? CurveId,
        string? Name,
        float? NearPlane,
        float? FarPlane,
        uint[]? Bindings
    ) : TimelineCommand
    {
        public override int? DurationFrames => Duration;
    }

    /// <summary>C006</summary>
    public sealed record C006(int? Enabled, int? Unknown2, int? Unknown3) : TimelineCommand;

    /// <summary>C009</summary>
    public sealed record Motion(int? Duration, int? Unknown1, string? MotionPath) : TimelineCommand
    {
        public override int? DurationFrames => Duration;
    }

    /// <summary>C010</summary>
    public sealed record TimedMotion(
        int? Duration,
        int? Unknown1,
        int? Flags,
        float? AnimationStart,
        float? AnimationEnd,
        string? MotionPath,
        int? Unknown2
    ) : TimelineCommand
    {
        public override int? DurationFrames => Duration;
    }

    /// <summary>C011</summary>
    public sealed record C011(int? Enabled, int? Unknown2) : TimelineCommand;

    /// <summary>C012</summary>
    public sealed record Effect(
        int? Duration,
        int? Unknown1,
        string? Path,
        byte? BindOrigin1,
        byte? BindType1,
        short? BindId1,
        byte? BindOrigin2,
        byte? BindType2,
        short? BindId2,
        float[]? Scale,
        float[]? Rotation,
        float[]? Position,
        float[]? Rgba,
        int? VisibilityValue,
        int? Unknown3
    ) : TimelineCommand
    {
        public override int? DurationFrames => Duration;
    }

    /// <summary>C013</summary>
    public sealed record TransformCurve(int? Duration, int? Unknown2, int? CurveId, int? Placement)
        : TimelineCommand
    {
        public override int? DurationFrames => Duration;
    }

    /// <summary>C014</summary>
    public sealed record C014(int? Enabled, int? Unknown2, int? ObjectPosition, int? ObjectControl)
        : TimelineCommand;

    /// <summary>C015</summary>
    public sealed record C015(int? Duration, int? Unknown2, int? WeaponSize, int? ObjectControl)
        : TimelineCommand
    {
        public override int? DurationFrames => Duration;
    }

    /// <summary>C018</summary>
    public sealed record Transform(
        int? Duration,
        int? Unknown1,
        Vector3? Translation,
        Vector3? Rotation,
        Vector3? Scale
    ) : TimelineCommand
    {
        public override int? DurationFrames => Duration;
    }

    /// <summary>C019</summary>
    public sealed record Visibility(int? Duration, int? Unknown1, int? VisibilityValue)
        : TimelineCommand
    {
        public override int? DurationFrames => Duration;
    }

    /// <summary>C021</summary>
    public sealed record C021(int? Unknown1, int? Unknown2, int? Unknown3, int? Unknown4)
        : TimelineCommand;

    /// <summary>C031</summary>
    public sealed record C031(int? Duration, int? Unknown1, ushort? Animation, short? TargetType)
        : TimelineCommand
    {
        public override int? DurationFrames => Duration;
    }

    /// <summary>C033</summary>
    public sealed record C033(int? Enabled, int? Unknown2) : TimelineCommand;

    /// <summary>C034</summary>
    public sealed record C034(int? Enabled, int? Unknown2) : TimelineCommand;

    /// <summary>C040</summary>
    public sealed record Motion40(
        int? Enabled,
        int? Unknown1,
        string? MotionPath,
        int? Unknown2,
        int? Unknown3,
        int? Unknown4
    ) : TimelineCommand;

    /// <summary>C042</summary>
    public sealed record C042(int? Enabled, int? Unknown2, int? BindId, int? SoundId)
        : TimelineCommand;

    /// <summary>C043</summary>
    public sealed record Weapon(
        int? Duration,
        int? Unknown1,
        int? Unknown2,
        short? WeaponId,
        short? BodyId,
        int? VariantId
    ) : TimelineCommand
    {
        public override int? DurationFrames => Duration;
    }

    /// <summary>C048</summary>
    public sealed record Subtitle(
        int? Enabled,
        int? Unknown1,
        int? SubtitleType,
        int? Unknown3,
        int? Unknown4,
        int? Unknown5,
        TimelineCaption[]? Captions,
        string? Key,
        int? Unknown6,
        int? Unknown7,
        int? Unknown8,
        int? Unknown9
    ) : TimelineCommand;

    /// <summary>C049</summary>
    public sealed record CutsceneEffect(
        int? Enabled,
        int? Unknown1,
        int? CurveId,
        string? Path,
        uint? SecondObject,
        byte? Unknown2,
        byte? BindType1,
        byte? BindType2,
        byte? Unknown3,
        ushort? BindId1,
        ushort? BindId2,
        ushort? Unknown4,
        byte? Flags,
        byte? Unknown5,
        int? Unknown6,
        int? Unknown7
    ) : TimelineCommand;

    /// <summary>C053</summary>
    public sealed record C053(
        int? Unknown1,
        int? Unknown2,
        short? BindId,
        short? SoundId,
        short? Unknown3,
        short? Flags
    ) : TimelineCommand;

    /// <summary>C055</summary>
    public sealed record C055(int? Duration, int? Unknown1, int? Enabled, int? Unknown3)
        : TimelineCommand
    {
        public override int? DurationFrames => Duration;
    }

    /// <summary>C056</summary>
    public sealed record C056(int? Duration, int? Unknown1, float? Unknown2) : TimelineCommand
    {
        public override int? DurationFrames => Duration;
    }

    /// <summary>C057</summary>
    public sealed record C057(int? Duration, int? Unknown1, float? Unknown2) : TimelineCommand
    {
        public override int? DurationFrames => Duration;
    }

    /// <summary>C058</summary>
    public sealed record C058(int? Duration, int? Unknown1, float? Unknown2, int? Unknown3)
        : TimelineCommand
    {
        public override int? DurationFrames => Duration;
    }

    /// <summary>C059</summary>
    public sealed record C059(int? Duration, int? Unknown1, int? Unknown2) : TimelineCommand
    {
        public override int? DurationFrames => Duration;
    }

    /// <summary>C063</summary>
    public sealed record Sound(
        int? LoopDuration,
        int? Unknown1,
        string? Path,
        int? SoundIndex,
        byte? PositionFlags,
        byte? BindId,
        short? Unknown2
    ) : TimelineCommand;

    /// <summary>C067</summary>
    public sealed record C067(int? Enabled, int? Unknown2) : TimelineCommand;

    /// <summary>C068</summary>
    public sealed record C068(int? Duration, int? Unknown2, float[]? Color1, float[]? Color2)
        : TimelineCommand
    {
        public override int? DurationFrames => Duration;
    }

    /// <summary>C075</summary>
    public sealed record C075(
        int? Enabled,
        int? Unknown1,
        int? Shape,
        float[]? Scale,
        float[]? Rotation,
        float[]? Position,
        float[]? Rgba,
        int? Unknown3,
        int? Unknown4
    ) : TimelineCommand;

    /// <summary>C082</summary>
    public sealed record C082(int? Duration, int? Unknown1, int? Unknown2, int? Unknown3)
        : TimelineCommand
    {
        public override int? DurationFrames => Duration;
    }

    /// <summary>C083</summary>
    public sealed record C083(int? Unknown1, int? Unknown2, int? Unknown3) : TimelineCommand;

    /// <summary>C084</summary>
    public sealed record C084(int? Unknown1, int? Unknown2, int? Unknown3) : TimelineCommand;

    /// <summary>C088</summary>
    public sealed record C088(int? Duration, int? Unknown2) : TimelineCommand
    {
        public override int? DurationFrames => Duration;
    }

    /// <summary>C089</summary>
    public sealed record C089(int? Duration, int? Unknown2, int? Unknown3) : TimelineCommand
    {
        public override int? DurationFrames => Duration;
    }

    /// <summary>C090</summary>
    public sealed record Motion90(
        int? Enabled,
        int? Unknown1,
        string? MotionPath,
        int? Unknown2,
        int? Unknown3
    ) : TimelineCommand;

    /// <summary>C093</summary>
    public sealed record ActorColor(
        int? Duration,
        int? Unknown1,
        float[]? Color1,
        float[]? Color2,
        int? Unknown4
    ) : TimelineCommand
    {
        public override int? DurationFrames => Duration;
    }

    /// <summary>C094</summary>
    public sealed record Fade(
        int? FadeTime,
        int? Unknown1,
        float? StartVisibility,
        float? EndVisibility,
        int[]? Filter
    ) : TimelineCommand;

    /// <summary>C095</summary>
    public sealed record C095(
        int? Unknown1,
        int? Unknown2,
        int? Unknown3,
        float? Unknown4,
        float? Unknown5
    ) : TimelineCommand;

    /// <summary>C100</summary>
    public sealed record WeaponVisibility(
        int? Enabled,
        int? Unknown2,
        short? VisibilityValue,
        short? Unknown3,
        int? Unknown4,
        int? Unknown5
    ) : TimelineCommand;

    /// <summary>C104</summary>
    public sealed record C104(int? Duration, int? Unknown1, int? Unknown2) : TimelineCommand
    {
        public override int? DurationFrames => Duration;
    }

    /// <summary>C107</summary>
    public sealed record C107(int? Enabled, int? Unknown2, int? TriggerRow, int? Unknown4)
        : TimelineCommand;

    /// <summary>C109</summary>
    public sealed record C109(int? Duration, int? Unknown1, int? Unknown2) : TimelineCommand
    {
        public override int? DurationFrames => Duration;
    }

    /// <summary>C110</summary>
    public sealed record C110(int? Duration, int? Unknown1, int? Unknown2) : TimelineCommand
    {
        public override int? DurationFrames => Duration;
    }

    /// <summary>C112</summary>
    public sealed record C112(int? Duration, int? Unknown1, Vector4? Color) : TimelineCommand
    {
        public override int? DurationFrames => Duration;
    }

    /// <summary>C113</summary>
    public sealed record C113(int? Duration, int? Unknown1, Vector4? Color) : TimelineCommand
    {
        public override int? DurationFrames => Duration;
    }

    /// <summary>C114</summary>
    public sealed record StreamingOrigin(
        int? Enabled,
        int? Unknown1,
        Vector3[]? Samples,
        ushort? Pass,
        ushort? Passes,
        int? Step,
        float? Until
    ) : TimelineCommand;

    /// <summary>C117</summary>
    public sealed record C117(int? Duration, int? Unknown2, int? CurveId) : TimelineCommand
    {
        public override int? DurationFrames => Duration;
    }

    /// <summary>C118</summary>
    public sealed record C118(int? TransitionTime, int? Unknown2, int? Unknown3) : TimelineCommand;

    /// <summary>C120</summary>
    public sealed record ControllerVibration(int? Duration, int? Unknown2, int? WaveType)
        : TimelineCommand
    {
        public override int? DurationFrames => Duration;
    }

    /// <summary>C124</summary>
    public sealed record C124(int? Enabled, int? Unknown2, int? Targetable) : TimelineCommand;

    /// <summary>C125</summary>
    public sealed record C125(int? Duration, int? Unknown1) : TimelineCommand
    {
        public override int? DurationFrames => Duration;
    }

    /// <summary>C131</summary>
    public sealed record C131(int? Enabled, int? Unknown2) : TimelineCommand;

    /// <summary>C133</summary>
    public sealed record C133(int? Duration, int? Unknown1, int? Unknown2, int? Unknown3)
        : TimelineCommand
    {
        public override int? DurationFrames => Duration;
    }

    /// <summary>C136</summary>
    public sealed record C136(int? Unknown1, int? Unknown2) : TimelineCommand;

    /// <summary>C139</summary>
    public sealed record C139(int? Enabled, int? Unknown2) : TimelineCommand;

    /// <summary>C142</summary>
    public sealed record C142(int? Duration, int? Unknown2, int? Position, int? FreezeLocation)
        : TimelineCommand
    {
        public override int? DurationFrames => Duration;
    }

    /// <summary>C143</summary>
    public sealed record C143(int? Enabled, int? Unknown2, int? BankId) : TimelineCommand;

    /// <summary>C144</summary>
    public sealed record C144(
        int? Duration,
        int? Unknown2,
        int? Unknown3,
        Vector2? CameraValue,
        Vector3? Nameplate
    ) : TimelineCommand
    {
        public override int? DurationFrames => Duration;
    }

    /// <summary>C161</summary>
    public sealed record C161(int? Enabled, int? Unknown2, int? Blink, int? Unknown4)
        : TimelineCommand;

    /// <summary>C168</summary>
    public sealed record C168(
        int? Duration,
        int? Unknown2,
        int? CurveId,
        int? Unknown4,
        int? Unknown5,
        int? Unknown6,
        int? Unknown7,
        int? Unknown8,
        int? Unknown9,
        int? Unknown10,
        int? Unknown11
    ) : TimelineCommand
    {
        public override int? DurationFrames => Duration;
    }

    /// <summary>C173</summary>
    public sealed record LoopEffect(
        int? LoopWait,
        int? Unknown2,
        string? Path,
        byte? BindOrigin1,
        byte? BindType1,
        short? BindId1,
        int? VisibilityValue,
        int? Limit,
        int? Unknown5,
        int? Unknown6,
        int? Unknown7,
        int? Unknown8,
        int? Unknown9,
        int? Unknown10,
        int? Unknown11,
        int? Unknown12
    ) : TimelineCommand;

    /// <summary>C174</summary>
    public sealed record C174(
        int? Duration,
        int? Unknown2,
        int? ObjectPosition,
        int? ObjectControl,
        int? FinalPosition,
        int? PositionDelay,
        int? Unknown6
    ) : TimelineCommand
    {
        public override int? DurationFrames => Duration;
    }

    /// <summary>C175</summary>
    public sealed record C175(
        int? Duration,
        int? Unknown2,
        int? ObjectScale,
        int? ObjectControl,
        int? FinalScale,
        int? ScaleDelay,
        int? Unknown7
    ) : TimelineCommand
    {
        public override int? DurationFrames => Duration;
    }

    /// <summary>C176</summary>
    public sealed record C176(
        int? Duration,
        int? Unknown2,
        int? CurveId,
        int? Unknown4,
        int? Unknown5,
        int? Unknown6,
        int? Unknown7
    ) : TimelineCommand
    {
        public override int? DurationFrames => Duration;
    }

    /// <summary>C177</summary>
    public sealed record C177(
        int? Duration,
        int? Unknown2,
        int? CurveId,
        int? Unknown4,
        int? Unknown5,
        int? Unknown6
    ) : TimelineCommand
    {
        public override int? DurationFrames => Duration;
    }

    /// <summary>C178</summary>
    public sealed record C178(
        int? Duration,
        int? Unknown2,
        int? CurveId,
        int? Unknown4,
        int? Unknown5,
        int? Unknown6
    ) : TimelineCommand
    {
        public override int? DurationFrames => Duration;
    }

    /// <summary>C187</summary>
    public sealed record C187(int? Duration, int? Unknown1, int? Part, int? Unknown2, int? Unknown3)
        : TimelineCommand
    {
        public override int? DurationFrames => Duration;
    }

    /// <summary>C188</summary>
    public sealed record C188(int? Unknown1, int? Unknown2) : TimelineCommand;

    /// <summary>C192</summary>
    public sealed record C192(
        int? Unknown1,
        int? Unknown2,
        int? Unknown3,
        int? Unknown4,
        int? Unknown5,
        int? Unknown6,
        int? Unknown7,
        int? Unknown8,
        int? Unknown9,
        int? Unknown10,
        int? Unknown11
    ) : TimelineCommand;

    /// <summary>C194</summary>
    public sealed record C194(int? Unknown1, int? Unknown2, int? Unknown3, int? Unknown4)
        : TimelineCommand;

    /// <summary>C197</summary>
    public sealed record C197(
        int? FadeTime,
        int? Unknown2,
        int? VoicelineNumber,
        int? BindPointId,
        int? SpeakType,
        int? Unknown6
    ) : TimelineCommand;

    /// <summary>C198</summary>
    public sealed record Prop(
        int? Duration,
        int? Unknown1,
        int? Unknown2,
        int? Unknown3,
        byte? SummonId,
        byte? AtchState,
        short? Unknown4,
        short? ModelId,
        short? BodyId,
        int? Variant
    ) : TimelineCommand
    {
        public override int? DurationFrames => Duration;
    }

    /// <summary>C199</summary>
    public sealed record C199(
        int? Enabled,
        int? Unknown1,
        int? BindPointId,
        int? Unknown2,
        int? ObjectControl
    ) : TimelineCommand;

    /// <summary>C202</summary>
    public sealed record C202(
        int? Unknown1,
        int? Unknown2,
        int? Unknown3,
        int? Unknown4,
        int? Unknown5,
        int? Unknown6
    ) : TimelineCommand;

    /// <summary>C203</summary>
    public sealed record C203(
        int? Duration,
        int? Unknown2,
        int? BindPointId,
        int? Rotation,
        int? ObjectControl,
        int? NoFollow,
        short? ScaleEnabled,
        short? Unknown3,
        float? Scale
    ) : TimelineCommand
    {
        public override int? DurationFrames => Duration;
    }

    /// <summary>C204</summary>
    public sealed record C204(int? Duration, int? Unknown2, int? Unknown3, int? Unknown4)
        : TimelineCommand
    {
        public override int? DurationFrames => Duration;
    }

    /// <summary>C211</summary>
    public sealed record C211(int? Duration, int? Unknown2, int? Unknown3, int? Unknown4)
        : TimelineCommand
    {
        public override int? DurationFrames => Duration;
    }

    /// <summary>C212</summary>
    public sealed record C212(
        int? Unknown1,
        int? Unknown2,
        int? Unknown3,
        int? Unknown4,
        float? Unknown5
    ) : TimelineCommand;

    /// <summary>C215</summary>
    public sealed record C215(int? Duration, int? Unknown2, int? Unknown3, int? Unknown4)
        : TimelineCommand
    {
        public override int? DurationFrames => Duration;
    }

    /// <summary>C216</summary>
    public sealed record C216(
        int? Enabled,
        int? Unknown2,
        int? SubtitleType,
        int? TextId,
        int? SpeakerId,
        float? Duration,
        int? Unknown7,
        int? Unknown8,
        int? Unknown9
    ) : TimelineCommand;

    /// <summary>C225</summary>
    public sealed record C225(int? Duration, int? Unknown1, int? Unknown2, int? Unknown3)
        : TimelineCommand
    {
        public override int? DurationFrames => Duration;
    }

    /// <summary>C230</summary>
    public sealed record C230(
        int? Enabled,
        int? Unknown2,
        int? Unknown3,
        int? BgmId,
        int? Unknown5,
        int? Unknown6,
        int? Unknown7
    ) : TimelineCommand;

    /// <summary>C234</summary>
    public sealed record C234(
        int? Unknown1,
        int? Unknown2,
        short? Unknown3,
        short? Unknown4,
        int? Unknown5,
        int? Unknown6
    ) : TimelineCommand;
}
