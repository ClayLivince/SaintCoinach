#nullable enable
using System;
using System.Numerics;

namespace SaintCoinach.Inspection;

public sealed partial class TmbFile
{
    private static TimelineCommand? ReadCommand(
        string tag,
        AssetBuffer file,
        AssetBuffer body,
        int origin
    )
    {
        var reader = new CommandReader(file, body, origin);
        return tag switch
        {
            "C002" => new TimelineCommand.NestedTimeline(
                Duration: reader.Int32(),
                Unknown1: reader.Int32(),
                Unknown2: reader.Int32(),
                Path: reader.Text()
            ),
            "C004" => new TimelineCommand.Camera(
                Duration: reader.Int32(),
                Unknown1: reader.Int32(),
                CurveId: reader.Int32(),
                Name: reader.Text(),
                NearPlane: reader.Single(),
                FarPlane: reader.Single(),
                Bindings: reader.Bindings()
            ),
            "C006" => new TimelineCommand.C006(
                Enabled: reader.Int32(),
                Unknown2: reader.Int32(),
                Unknown3: reader.Int32()
            ),
            "C009" => new TimelineCommand.Motion(
                Duration: reader.Int32(),
                Unknown1: reader.Int32(),
                MotionPath: reader.Text()
            ),
            "C010" => new TimelineCommand.TimedMotion(
                Duration: reader.Int32(),
                Unknown1: reader.Int32(),
                Flags: reader.Int32(),
                AnimationStart: reader.Single(),
                AnimationEnd: reader.Single(),
                MotionPath: reader.Text(),
                Unknown2: reader.Int32()
            ),
            "C011" => new TimelineCommand.C011(Enabled: reader.Int32(), Unknown2: reader.Int32()),
            "C012" => new TimelineCommand.Effect(
                Duration: reader.Int32(),
                Unknown1: reader.Int32(),
                Path: reader.Text(),
                BindOrigin1: reader.Byte(),
                BindType1: reader.Byte(),
                BindId1: reader.Int16(),
                BindOrigin2: reader.Byte(),
                BindType2: reader.Byte(),
                BindId2: reader.Int16(),
                Scale: reader.Floats(),
                Rotation: reader.Floats(),
                Position: reader.Floats(),
                Rgba: reader.Floats(),
                VisibilityValue: reader.Int32(),
                Unknown3: reader.Int32()
            ),
            "C013" => new TimelineCommand.TransformCurve(
                Duration: reader.Int32(),
                Unknown2: reader.Int32(),
                CurveId: reader.Int32(),
                Placement: reader.Int32()
            ),
            "C014" => new TimelineCommand.C014(
                Enabled: reader.Int32(),
                Unknown2: reader.Int32(),
                ObjectPosition: reader.Int32(),
                ObjectControl: reader.Int32()
            ),
            "C015" => new TimelineCommand.C015(
                Duration: reader.Int32(),
                Unknown2: reader.Int32(),
                WeaponSize: reader.Int32(),
                ObjectControl: reader.Int32()
            ),
            "C018" => new TimelineCommand.Transform(
                Duration: reader.Int32(),
                Unknown1: reader.Int32(),
                Translation: reader.Vector3(),
                Rotation: reader.Vector3(),
                Scale: reader.Vector3()
            ),
            "C019" => new TimelineCommand.Visibility(
                Duration: reader.Int32(),
                Unknown1: reader.Int32(),
                VisibilityValue: reader.Int32()
            ),
            "C021" => new TimelineCommand.C021(
                Unknown1: reader.Int32(),
                Unknown2: reader.Int32(),
                Unknown3: reader.Int32(),
                Unknown4: reader.Int32()
            ),
            "C031" => new TimelineCommand.C031(
                Duration: reader.Int32(),
                Unknown1: reader.Int32(),
                Animation: reader.UInt16(),
                TargetType: reader.Int16()
            ),
            "C033" => new TimelineCommand.C033(Enabled: reader.Int32(), Unknown2: reader.Int32()),
            "C034" => new TimelineCommand.C034(Enabled: reader.Int32(), Unknown2: reader.Int32()),
            "C040" => new TimelineCommand.Motion40(
                Enabled: reader.Int32(),
                Unknown1: reader.Int32(),
                MotionPath: reader.Text(),
                Unknown2: reader.Int32(),
                Unknown3: reader.Int32(),
                Unknown4: reader.Int32()
            ),
            "C042" => new TimelineCommand.C042(
                Enabled: reader.Int32(),
                Unknown2: reader.Int32(),
                BindId: reader.Int32(),
                SoundId: reader.Int32()
            ),
            "C043" => new TimelineCommand.Weapon(
                Duration: reader.Int32(),
                Unknown1: reader.Int32(),
                Unknown2: reader.Int32(),
                WeaponId: reader.Int16(),
                BodyId: reader.Int16(),
                VariantId: reader.Int32()
            ),
            "C048" => new TimelineCommand.Subtitle(
                Enabled: reader.Int32(),
                Unknown1: reader.Int32(),
                SubtitleType: reader.Int32(),
                Unknown3: reader.Int32(),
                Unknown4: reader.Int32(),
                Unknown5: reader.Int32(),
                Captions: reader.Captions(),
                Key: reader.Text(),
                Unknown6: reader.Int32(),
                Unknown7: reader.Int32(),
                Unknown8: reader.Int32(),
                Unknown9: reader.Int32()
            ),
            "C049" => new TimelineCommand.CutsceneEffect(
                Enabled: reader.Int32(),
                Unknown1: reader.Int32(),
                CurveId: reader.Int32(),
                Path: reader.Text(),
                SecondObject: reader.UInt32(),
                Unknown2: reader.Byte(),
                BindType1: reader.Byte(),
                BindType2: reader.Byte(),
                Unknown3: reader.Byte(),
                BindId1: reader.UInt16(),
                BindId2: reader.UInt16(),
                Unknown4: reader.UInt16(),
                Flags: reader.Byte(),
                Unknown5: reader.Byte(),
                Unknown6: reader.Int32(),
                Unknown7: reader.Int32()
            ),
            "C053" => new TimelineCommand.C053(
                Unknown1: reader.Int32(),
                Unknown2: reader.Int32(),
                BindId: reader.Int16(),
                SoundId: reader.Int16(),
                Unknown3: reader.Int16(),
                Flags: reader.Int16()
            ),
            "C055" => new TimelineCommand.C055(
                Duration: reader.Int32(),
                Unknown1: reader.Int32(),
                Enabled: reader.Int32(),
                Unknown3: reader.Int32()
            ),
            "C056" => new TimelineCommand.C056(
                Duration: reader.Int32(),
                Unknown1: reader.Int32(),
                Unknown2: reader.Single()
            ),
            "C057" => new TimelineCommand.C057(
                Duration: reader.Int32(),
                Unknown1: reader.Int32(),
                Unknown2: reader.Single()
            ),
            "C058" => new TimelineCommand.C058(
                Duration: reader.Int32(),
                Unknown1: reader.Int32(),
                Unknown2: reader.Single(),
                Unknown3: reader.Int32()
            ),
            "C059" => new TimelineCommand.C059(
                Duration: reader.Int32(),
                Unknown1: reader.Int32(),
                Unknown2: reader.Int32()
            ),
            "C063" => new TimelineCommand.Sound(
                LoopDuration: reader.Int32(),
                Unknown1: reader.Int32(),
                Path: reader.Text(),
                SoundIndex: reader.Int32(),
                PositionFlags: reader.Byte(),
                BindId: reader.Byte(),
                Unknown2: reader.Int16()
            ),
            "C067" => new TimelineCommand.C067(Enabled: reader.Int32(), Unknown2: reader.Int32()),
            "C068" => new TimelineCommand.C068(
                Duration: reader.Int32(),
                Unknown2: reader.Int32(),
                Color1: reader.Floats(),
                Color2: reader.Floats()
            ),
            "C075" => new TimelineCommand.C075(
                Enabled: reader.Int32(),
                Unknown1: reader.Int32(),
                Shape: reader.Int32(),
                Scale: reader.Floats(),
                Rotation: reader.Floats(),
                Position: reader.Floats(),
                Rgba: reader.Floats(),
                Unknown3: reader.Int32(),
                Unknown4: reader.Int32()
            ),
            "C082" => new TimelineCommand.C082(
                Duration: reader.Int32(),
                Unknown1: reader.Int32(),
                Unknown2: reader.Int32(),
                Unknown3: reader.Int32()
            ),
            "C083" => new TimelineCommand.C083(
                Unknown1: reader.Int32(),
                Unknown2: reader.Int32(),
                Unknown3: reader.Int32()
            ),
            "C084" => new TimelineCommand.C084(
                Unknown1: reader.Int32(),
                Unknown2: reader.Int32(),
                Unknown3: reader.Int32()
            ),
            "C088" => new TimelineCommand.C088(Duration: reader.Int32(), Unknown2: reader.Int32()),
            "C089" => new TimelineCommand.C089(
                Duration: reader.Int32(),
                Unknown2: reader.Int32(),
                Unknown3: reader.Int32()
            ),
            "C090" => new TimelineCommand.Motion90(
                Enabled: reader.Int32(),
                Unknown1: reader.Int32(),
                MotionPath: reader.Text(),
                Unknown2: reader.Int32(),
                Unknown3: reader.Int32()
            ),
            "C093" => new TimelineCommand.ActorColor(
                Duration: reader.Int32(),
                Unknown1: reader.Int32(),
                Color1: reader.Floats(),
                Color2: reader.Floats(),
                Unknown4: reader.Int32()
            ),
            "C094" => new TimelineCommand.Fade(
                FadeTime: reader.Int32(),
                Unknown1: reader.Int32(),
                StartVisibility: reader.Single(),
                EndVisibility: reader.Single(),
                Filter: reader.Filter()
            ),
            "C095" => new TimelineCommand.C095(
                Unknown1: reader.Int32(),
                Unknown2: reader.Int32(),
                Unknown3: reader.Int32(),
                Unknown4: reader.Single(),
                Unknown5: reader.Single()
            ),
            "C100" => new TimelineCommand.WeaponVisibility(
                Enabled: reader.Int32(),
                Unknown2: reader.Int32(),
                VisibilityValue: reader.Int16(),
                Unknown3: reader.Int16(),
                Unknown4: reader.Int32(),
                Unknown5: reader.Int32()
            ),
            "C104" => new TimelineCommand.C104(
                Duration: reader.Int32(),
                Unknown1: reader.Int32(),
                Unknown2: reader.Int32()
            ),
            "C107" => new TimelineCommand.C107(
                Enabled: reader.Int32(),
                Unknown2: reader.Int32(),
                TriggerRow: reader.Int32(),
                Unknown4: reader.Int32()
            ),
            "C109" => new TimelineCommand.C109(
                Duration: reader.Int32(),
                Unknown1: reader.Int32(),
                Unknown2: reader.Int32()
            ),
            "C110" => new TimelineCommand.C110(
                Duration: reader.Int32(),
                Unknown1: reader.Int32(),
                Unknown2: reader.Int32()
            ),
            "C112" => new TimelineCommand.C112(
                Duration: reader.Int32(),
                Unknown1: reader.Int32(),
                Color: reader.Vector4()
            ),
            "C113" => new TimelineCommand.C113(
                Duration: reader.Int32(),
                Unknown1: reader.Int32(),
                Color: reader.Vector4()
            ),
            "C114" => new TimelineCommand.StreamingOrigin(
                Enabled: reader.Int32(),
                Unknown1: reader.Int32(),
                Samples: reader.Vectors(),
                Pass: reader.UInt16(),
                Passes: reader.UInt16(),
                Step: reader.Int32(),
                Until: reader.Single()
            ),
            "C117" => new TimelineCommand.C117(
                Duration: reader.Int32(),
                Unknown2: reader.Int32(),
                CurveId: reader.Int32()
            ),
            "C118" => new TimelineCommand.C118(
                TransitionTime: reader.Int32(),
                Unknown2: reader.Int32(),
                Unknown3: reader.Int32()
            ),
            "C120" => new TimelineCommand.ControllerVibration(
                Duration: reader.Int32(),
                Unknown2: reader.Int32(),
                WaveType: reader.Int32()
            ),
            "C124" => new TimelineCommand.C124(
                Enabled: reader.Int32(),
                Unknown2: reader.Int32(),
                Targetable: reader.Int32()
            ),
            "C125" => new TimelineCommand.C125(Duration: reader.Int32(), Unknown1: reader.Int32()),
            "C131" => new TimelineCommand.C131(Enabled: reader.Int32(), Unknown2: reader.Int32()),
            "C133" => new TimelineCommand.C133(
                Duration: reader.Int32(),
                Unknown1: reader.Int32(),
                Unknown2: reader.Int32(),
                Unknown3: reader.Int32()
            ),
            "C136" => new TimelineCommand.C136(Unknown1: reader.Int32(), Unknown2: reader.Int32()),
            "C139" => new TimelineCommand.C139(Enabled: reader.Int32(), Unknown2: reader.Int32()),
            "C142" => new TimelineCommand.C142(
                Duration: reader.Int32(),
                Unknown2: reader.Int32(),
                Position: reader.Int32(),
                FreezeLocation: reader.Int32()
            ),
            "C143" => new TimelineCommand.C143(
                Enabled: reader.Int32(),
                Unknown2: reader.Int32(),
                BankId: reader.Int32()
            ),
            "C144" => new TimelineCommand.C144(
                Duration: reader.Int32(),
                Unknown2: reader.Int32(),
                Unknown3: reader.Int32(),
                CameraValue: reader.Vector2(),
                Nameplate: reader.Vector3()
            ),
            "C161" => new TimelineCommand.C161(
                Enabled: reader.Int32(),
                Unknown2: reader.Int32(),
                Blink: reader.Int32(),
                Unknown4: reader.Int32()
            ),
            "C168" => new TimelineCommand.C168(
                Duration: reader.Int32(),
                Unknown2: reader.Int32(),
                CurveId: reader.Int32(),
                Unknown4: reader.Int32(),
                Unknown5: reader.Int32(),
                Unknown6: reader.Int32(),
                Unknown7: reader.Int32(),
                Unknown8: reader.Int32(),
                Unknown9: reader.Int32(),
                Unknown10: reader.Int32(),
                Unknown11: reader.Int32()
            ),
            "C173" => new TimelineCommand.LoopEffect(
                LoopWait: reader.Int32(),
                Unknown2: reader.Int32(),
                Path: reader.Text(),
                BindOrigin1: reader.Byte(),
                BindType1: reader.Byte(),
                BindId1: reader.Int16(),
                VisibilityValue: reader.Int32(),
                Limit: reader.Int32(),
                Unknown5: reader.Int32(),
                Unknown6: reader.Int32(),
                Unknown7: reader.Int32(),
                Unknown8: reader.Int32(),
                Unknown9: reader.Int32(),
                Unknown10: reader.Int32(),
                Unknown11: reader.Int32(),
                Unknown12: reader.Int32()
            ),
            "C174" => new TimelineCommand.C174(
                Duration: reader.Int32(),
                Unknown2: reader.Int32(),
                ObjectPosition: reader.Int32(),
                ObjectControl: reader.Int32(),
                FinalPosition: reader.Int32(),
                PositionDelay: reader.Int32(),
                Unknown6: reader.Int32()
            ),
            "C175" => new TimelineCommand.C175(
                Duration: reader.Int32(),
                Unknown2: reader.Int32(),
                ObjectScale: reader.Int32(),
                ObjectControl: reader.Int32(),
                FinalScale: reader.Int32(),
                ScaleDelay: reader.Int32(),
                Unknown7: reader.Int32()
            ),
            "C176" => new TimelineCommand.C176(
                Duration: reader.Int32(),
                Unknown2: reader.Int32(),
                CurveId: reader.Int32(),
                Unknown4: reader.Int32(),
                Unknown5: reader.Int32(),
                Unknown6: reader.Int32(),
                Unknown7: reader.Int32()
            ),
            "C177" => new TimelineCommand.C177(
                Duration: reader.Int32(),
                Unknown2: reader.Int32(),
                CurveId: reader.Int32(),
                Unknown4: reader.Int32(),
                Unknown5: reader.Int32(),
                Unknown6: reader.Int32()
            ),
            "C178" => new TimelineCommand.C178(
                Duration: reader.Int32(),
                Unknown2: reader.Int32(),
                CurveId: reader.Int32(),
                Unknown4: reader.Int32(),
                Unknown5: reader.Int32(),
                Unknown6: reader.Int32()
            ),
            "C187" => new TimelineCommand.C187(
                Duration: reader.Int32(),
                Unknown1: reader.Int32(),
                Part: reader.Int32(),
                Unknown2: reader.Int32(),
                Unknown3: reader.Int32()
            ),
            "C188" => new TimelineCommand.C188(Unknown1: reader.Int32(), Unknown2: reader.Int32()),
            "C192" => new TimelineCommand.C192(
                Unknown1: reader.Int32(),
                Unknown2: reader.Int32(),
                Unknown3: reader.Int32(),
                Unknown4: reader.Int32(),
                Unknown5: reader.Int32(),
                Unknown6: reader.Int32(),
                Unknown7: reader.Int32(),
                Unknown8: reader.Int32(),
                Unknown9: reader.Int32(),
                Unknown10: reader.Int32(),
                Unknown11: reader.Int32()
            ),
            "C194" => new TimelineCommand.C194(
                Unknown1: reader.Int32(),
                Unknown2: reader.Int32(),
                Unknown3: reader.Int32(),
                Unknown4: reader.Int32()
            ),
            "C197" => new TimelineCommand.C197(
                FadeTime: reader.Int32(),
                Unknown2: reader.Int32(),
                VoicelineNumber: reader.Int32(),
                BindPointId: reader.Int32(),
                SpeakType: reader.Int32(),
                Unknown6: reader.Int32()
            ),
            "C198" => new TimelineCommand.Prop(
                Duration: reader.Int32(),
                Unknown1: reader.Int32(),
                Unknown2: reader.Int32(),
                Unknown3: reader.Int32(),
                SummonId: reader.Byte(),
                AtchState: reader.Byte(),
                Unknown4: reader.Int16(),
                ModelId: reader.Int16(),
                BodyId: reader.Int16(),
                Variant: reader.Int32()
            ),
            "C199" => new TimelineCommand.C199(
                Enabled: reader.Int32(),
                Unknown1: reader.Int32(),
                BindPointId: reader.Int32(),
                Unknown2: reader.Int32(),
                ObjectControl: reader.Int32()
            ),
            "C202" => new TimelineCommand.C202(
                Unknown1: reader.Int32(),
                Unknown2: reader.Int32(),
                Unknown3: reader.Int32(),
                Unknown4: reader.Int32(),
                Unknown5: reader.Int32(),
                Unknown6: reader.Int32()
            ),
            "C203" => new TimelineCommand.C203(
                Duration: reader.Int32(),
                Unknown2: reader.Int32(),
                BindPointId: reader.Int32(),
                Rotation: reader.Int32(),
                ObjectControl: reader.Int32(),
                NoFollow: reader.Int32(),
                ScaleEnabled: reader.Int16(),
                Unknown3: reader.Int16(),
                Scale: reader.Single()
            ),
            "C204" => new TimelineCommand.C204(
                Duration: reader.Int32(),
                Unknown2: reader.Int32(),
                Unknown3: reader.Int32(),
                Unknown4: reader.Int32()
            ),
            "C211" => new TimelineCommand.C211(
                Duration: reader.Int32(),
                Unknown2: reader.Int32(),
                Unknown3: reader.Int32(),
                Unknown4: reader.Int32()
            ),
            "C212" => new TimelineCommand.C212(
                Unknown1: reader.Int32(),
                Unknown2: reader.Int32(),
                Unknown3: reader.Int32(),
                Unknown4: reader.Int32(),
                Unknown5: reader.Single()
            ),
            "C215" => new TimelineCommand.C215(
                Duration: reader.Int32(),
                Unknown2: reader.Int32(),
                Unknown3: reader.Int32(),
                Unknown4: reader.Int32()
            ),
            "C216" => new TimelineCommand.C216(
                Enabled: reader.Int32(),
                Unknown2: reader.Int32(),
                SubtitleType: reader.Int32(),
                TextId: reader.Int32(),
                SpeakerId: reader.Int32(),
                Duration: reader.Single(),
                Unknown7: reader.Int32(),
                Unknown8: reader.Int32(),
                Unknown9: reader.Int32()
            ),
            "C225" => new TimelineCommand.C225(
                Duration: reader.Int32(),
                Unknown1: reader.Int32(),
                Unknown2: reader.Int32(),
                Unknown3: reader.Int32()
            ),
            "C230" => new TimelineCommand.C230(
                Enabled: reader.Int32(),
                Unknown2: reader.Int32(),
                Unknown3: reader.Int32(),
                BgmId: reader.Int32(),
                Unknown5: reader.Int32(),
                Unknown6: reader.Int32(),
                Unknown7: reader.Int32()
            ),
            "C234" => new TimelineCommand.C234(
                Unknown1: reader.Int32(),
                Unknown2: reader.Int32(),
                Unknown3: reader.Int16(),
                Unknown4: reader.Int16(),
                Unknown5: reader.Int32(),
                Unknown6: reader.Int32()
            ),
            _ => null,
        };
    }

    // All offsets point from the start of the command body into the containing TMLB.
    private sealed class CommandReader(AssetBuffer file, AssetBuffer body, int origin)
    {
        // The common ID and start time have already been read.
        private int position = 4;

        private int? Take(int width)
        {
            int start = position;
            position += width;
            return position <= body.Length ? start : null;
        }

        public byte? Byte() => Take(1) is int p ? body.ReadByte(p) : null;

        public short? Int16() => Take(2) is int p ? body.ReadInt16(p) : null;

        public ushort? UInt16() => Take(2) is int p ? body.ReadUInt16(p) : null;

        public int? Int32() => Take(4) is int p ? body.ReadInt32(p) : null;

        public uint? UInt32() => Take(4) is int p ? body.ReadUInt32(p) : null;

        public float? Single() => Take(4) is int p ? body.ReadSingle(p) : null;

        public Vector2? Vector2() =>
            Take(8) is int p
                ? new System.Numerics.Vector2(body.ReadSingle(p), body.ReadSingle(p + 4))
                : null;

        public Vector3? Vector3() => Take(12) is int p ? body.ReadVector3(p) : null;

        public Vector4? Vector4() =>
            Take(16) is int p
                ? new System.Numerics.Vector4(body.ReadVector3(p), body.ReadSingle(p + 12))
                : null;

        public uint[]? Bindings() =>
            Take(68) is int p ? body.Rows(p, 17, 4, body.ReadUInt32) : null;

        private int? Target() =>
            Int32() is int offset && offset != 0 ? checked(origin + offset) : null;

        public string? Text() => Target() is int offset ? file.Text(offset) : null;

        public int[]? Filter() =>
            Target() is int offset ? file.Rows(offset, 5, 4, file.ReadInt32) : null;

        private T[]? ArrayField<T>(int stride, Func<int, T> read)
        {
            var offset = Target();
            var count = Int32();
            return offset.HasValue && count.HasValue
                ? file.Rows(offset.Value, count.Value, stride, read)
                : null;
        }

        public float[]? Floats() => ArrayField(4, file.ReadSingle);

        public Vector3[]? Vectors() => ArrayField(12, file.ReadVector3);

        public TimelineCaption[]? Captions() =>
            ArrayField(
                12,
                p => new TimelineCaption(
                    file.ReadInt32(p),
                    file.ReadInt32(p + 4),
                    file.ReadInt32(p + 8)
                )
            );
    }
}
