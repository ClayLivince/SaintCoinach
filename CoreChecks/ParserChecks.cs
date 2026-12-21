#nullable enable
using System.Runtime.InteropServices;
using System.Text;
using SaintCoinach.Imaging;
using SaintCoinach.Inspection;
using Graphics = SaintCoinach.Graphics;

internal static class ParserChecks
{
    public static void Run()
    {
        static void Check(bool value, string message)
        {
            if (!value)
                throw new InvalidDataException(message);
        }
        // These records are read directly from disk. Check field boundaries as well as total sizes.
        static void CheckLayout<T>(int size)
            where T : struct =>
            Check(
                Marshal.SizeOf<T>() == size,
                $"Unexpected record size for {typeof(T).FullName}, expected {size}, got {Marshal.SizeOf<T>()}"
            );
        static void CheckOffset<T>(string field, int offset)
            where T : struct =>
            Check(
                Marshal.OffsetOf<T>(field).ToInt32() == offset,
                $"Unexpected offset for {typeof(T).Name}.{field}"
            );
        CheckLayout<Graphics.Lgb.LgbFile.HeaderData>(36);
        CheckLayout<Graphics.Lgb.LgbGroup.HeaderData>(56);
        CheckOffset<Graphics.Lgb.LgbGroup.HeaderData>(
            nameof(Graphics.Lgb.LgbGroup.HeaderData.Unknown11),
            52
        );
        CheckOffset<Graphics.Lgb.LgbGroup.HeaderData>(
            nameof(Graphics.Lgb.LgbGroup.HeaderData.FestivalPhaseId),
            26
        );
        CheckLayout<Graphics.ModelDefinitionHeader>(0x38);
        CheckLayout<Graphics.VertexFormatElement>(8);
        CheckOffset<Graphics.VertexFormatElement>(
            nameof(Graphics.VertexFormatElement.UsageIndex),
            4
        );
        CheckLayout<Graphics.ModelHeader>(0x3C);
        CheckLayout<Graphics.ModelElement>(0x20);
        CheckLayout<Graphics.TerrainShadowMesh>(0x14);
        CheckLayout<Graphics.TerrainShadowSubmesh>(0xC);
        CheckLayout<Graphics.ShapeHeader>(0x10);
        CheckLayout<Graphics.ShapeMeshHeader>(0xC);
        CheckLayout<Graphics.ShapeReplacement>(0x4);
        CheckLayout<Graphics.MaterialHeader>(0x10);
        CheckLayout<Graphics.MaterialMetadataHeader>(0xC);
        CheckLayout<Graphics.PapFile.HeaderData>(0x1A);
        CheckLayout<Graphics.ImcVariant>(0x6);
        CheckOffset<Graphics.ModelDefinitionHeader>(
            nameof(Graphics.ModelDefinitionHeader.LodCount),
            0x16
        );
        CheckOffset<Graphics.ModelDefinitionHeader>(
            nameof(Graphics.ModelDefinitionHeader.ModelClipDistance),
            0x1C
        );
        CheckOffset<Graphics.ModelDefinitionHeader>(
            nameof(Graphics.ModelDefinitionHeader.FaceVertexCount),
            0x30
        );
        CheckOffset<Graphics.PapFile.HeaderData>(
            nameof(Graphics.PapFile.HeaderData.AnimationOffset),
            0xE
        );
        CheckOffset<Graphics.ImcVariant>(nameof(Graphics.ImcVariant.VfxId), 0x4);

        static void Reject(Action run)
        {
            try
            {
                run();
            }
            catch (InvalidDataException)
            {
                return;
            }
            throw new Exception("Accepted truncated record");
        }
        foreach (bool modern in new[] { false, true })
        {
            var data = new byte[16 + (modern ? 64 : 44)];
            "die"u8.CopyTo(data);
            if (modern)
                "21"u8.CopyTo(data.AsSpan(4));
            data[8] = 1;
            data[modern ? 48 : 16] = 17;
            data[modern ? 16 : 44] = 65;
            var eid = EidFile.Read(data);
            Check(eid.Radians == modern && eid.Points.Length == 1, "EID variant");
            Reject(() => EidFile.Read(data[..^1]));
        }
        byte[] est = [1, 0, 0, 0, 2, 0, 3, 0, 5, 0];
        var table = new EstFile(est);
        Check(table.Find(3, 2) == 5 && table.Find(2, 3) == null, "EST key order");
        Reject(() => new EstFile(est[..^1]));
        var sh = new byte[40];
        "ShCd"u8.CopyTo(sh);
        sh[5] = 5;
        sh[7] = 1;
        sh[12] = 40;
        sh[16] = 36;
        sh[20] = 40;
        sh[28] = 4;
        "DXBC"u8.CopyTo(sh.AsSpan(36));
        var program = ShaderFile.Read(sh).Programs.Single();
        Check(
            program.Stage == ShaderStageKind.Pixel && program.Blob.Span.SequenceEqual("DXBC"u8),
            "Legacy SHCD"
        );
        sh[28] = 5;
        Reject(() => ShaderFile.Read(sh));
        var f = new byte[112];
        "fcsv"u8.CopyTo(f);
        f[8] = 16;
        f[12] = 80;
        "fthd"u8.CopyTo(f.AsSpan(16));
        f[20] = 1;
        f[48] = 65;
        f[54] = 7;
        f[60] = 9;
        f[62] = 254;
        "knhd"u8.CopyTo(f.AsSpan(80));
        f[84] = 1;
        f[96] = 65;
        f[100] = 66;
        f.AsSpan(108).Fill(255);
        var font = FdtFile.Read(f);
        Check(
            font.Glyph(new Rune(65)) is { Channel: 3, TextureFile: 1, AdvanceWidth: 7 }
                && font.KerningBetween(new Rune(65), new Rune(66)) == -1,
            "FDT padded tables and signed offsets"
        );
        Reject(() => FdtFile.Read(f[..^1]));
        Check(
            ImageConverter
                .GetA8R8G8B8([117], ImageFormat.L8, 1, 1)
                .AsSpan()
                .SequenceEqual(new byte[] { 117, 117, 117, 255 }),
            "TEX luminance"
        );
        Check(
            ImageConverter.GetA8R8G8B8([0, 0, 128, 63], ImageFormat.R32Float, 1, 1)[0] == 255,
            "TEX float"
        );
        var imc = new SaintCoinach.Graphics.ImcFile([
            4,
            0,
            5,
            0,
            1,
            2,
            255,
            7,
            3,
            244,
            9,
            0,
            0,
            0,
            0,
            0,
            7,
            0,
            0,
            0,
            0,
            0,
            8,
        ]);
        Check(
            !imc.MatchesHeader
                && imc.TrailingBytes == 1
                && imc.Entries.Count == 3
                && imc.Entry(0, 0)
                    is {
                        MaterialId: 1,
                        DecalId: 2,
                        AttributeMask: 1023,
                        SoundId: 1,
                        VfxId: 3,
                        MaterialAnimationId: 4
                    }
                && imc.Entry(2, 0)?.MaterialId == 9
                && imc.Entry(0, 1)?.MaterialId == 7
                && imc.Entry(2, 1) == null
                && imc.Entry(1, 0) == null
                && imc.Entry(16, 0) == null,
            "IMC packed parts and partial row"
        );
        var shortImc = new SaintCoinach.Graphics.ImcFile([0, 0, 3, 0, 4, 0, 0, 0, 0, 0]);
        Check(
            !shortImc.MatchesHeader && shortImc.Parts.Count == 1 && shortImc.Entry(1, 0) == null,
            "Missing IMC default part"
        );
        var raw = InterleavedPap();
        var binding = SaintCoinach.Graphics.PapFile.ReadBindings(raw).Single();
        Check(
            binding.Frames == 2
                && binding.Bones.Single() == 5
                && binding.Skeleton == "tester"
                && binding.Sample(-1)[0].Translation.X == 1
                && binding.Sample(.5f)[0].Translation.X == 2
                && binding.Sample(2)[0].Translation.X == 3,
            "PAP uncompressed track interpolation"
        );
        var legacy = new byte[raw.Length + 6];
        legacy[0] = 1;
        "old_clip"u8.CopyTo(legacy.AsSpan(8));
        raw.AsSpan(26).CopyTo(legacy.AsSpan(32));
        Check(
            SaintCoinach.Graphics.PapFile.ReadClips(legacy).Single().Name == "old_clip"
                && SaintCoinach
                    .Graphics.PapFile.ReadBindings(legacy)
                    .Single()
                    .Sample(.5f)[0]
                    .Translation.X == 2,
            "Legacy PAP"
        );
        Reject(() => SaintCoinach.Graphics.PapFile.ReadHeader(legacy[..40]));
        raw[^1] = 0;
        Reject(() => SaintCoinach.Graphics.PapFile.ReadBindings(raw));
        var cmp = new byte[178 * 1024 + 80 * 56];
        int clan = 18 * 1024 + 31 * 5120;
        cmp[clan + 1024 + 8] = 33;
        cmp[clan + 1024 + 12] = 77;
        BitConverter.TryWriteBytes(cmp.AsSpan(178 * 1024 + 71 * 56 + 16), 1.125f);
        var make = CmpFile.Read(cmp);
        Check(
            make.Scale(16)?.FemaleHeight.X == 1.125f
                && make.Clan(16, 1)?.Hair[1].R == 33
                && make.Clan(16, 1)?.Sheen[1].R == 77
                && make.Scale(0) == null,
            "CMP tribe slots and interleaved hair"
        );
        Reject(() => CmpFile.Read(cmp[..^1]));
        var uld = new byte[176];
        "uldh0100"u8.CopyTo(uld);
        uld[8] = 16;
        uld[12] = 64;
        "atkh"u8.CopyTo(uld.AsSpan(16));
        "atkh"u8.CopyTo(uld.AsSpan(64));
        uld[72] = 40;
        "ashd0101"u8.CopyTo(uld.AsSpan(104));
        uld[112] = 1;
        uld[120] = 7;
        uld[172] = 3;
        Check(
            UldFile.Read(uld).Textures.Single() is { Id: 7, ThemeMask: 3 },
            "ULD second section base"
        );
        Reject(() => UldFile.Read(uld[..^1]));
        static byte[] Block(string tag, params byte[][] items)
        {
            byte[] payload = items.SelectMany(x => x).ToArray();
            byte[] bytes = new byte[8 + ((payload.Length + 3) & ~3)];
            Encoding.ASCII.GetBytes(new string(tag.Reverse().ToArray())).CopyTo(bytes, 0);
            BitConverter.TryWriteBytes(bytes.AsSpan(4), payload.Length);
            payload.CopyTo(bytes, 8);
            return bytes;
        }
        var first = Block("Id", BitConverter.GetBytes(1));
        var second = Block("Id", BitConverter.GetBytes(2));
        var avfx = Block(
            "AVFX",
            Block("Ver", BitConverter.GetBytes(1)),
            Block("RvSx", BitConverter.GetBytes(0.25f)),
            Block("RvSy", BitConverter.GetBytes(2f)),
            Block("RvSz", BitConverter.GetBytes(3f)),
            Block("bFG", new byte[] { 1 }),
            Block("Emit", Block("ItPr", first), Block("ItEm", first, second))
        );
        var effect = AvfxFile.Read(avfx);
        Check(
            effect.FitGround == true
                && effect.RevisedScale == new System.Numerics.Vector3(.25f, 2, 3),
            "AVFX revision"
        );
        var emitter = effect.Emitters.Single();
        var material = new byte[44];
        material[8] = 4;
        material[20 + 6] = 1;
        BitConverter.GetBytes((0x3e0 << 10) | (13 << 6) | 2).CopyTo(material, 36);
        material[40] = 255;
        material[41] = 17;
        var sampler = SaintCoinach.Graphics.MtrlFile.Read(material).Samplers.Single();
        Check(
            sampler.BoundTexture == null
                && sampler.LodBias == -1
                && sampler.Anisotropic
                && sampler.AddressU == SaintCoinach.Graphics.TextureAddressMode.ClampToEdge,
            "MTRL sampler"
        );
        Reject(() => SaintCoinach.Graphics.MtrlFile.Read(material[..^1]));
        Check(emitter.EmitterItems.Single().Int(AvfxTag.Id) == 2, "AVFX cumulative emitter list");
        Reject(() => AvfxFile.Read(avfx[..^1]));
        byte[] weights = [2, 0, 0, 0, 0, 0, 0, 0, 1, 0, 0, 0, 0, 0, 128, 63];
        Check(MdwFile.Read(weights).Weights[1].Single() == 1, "MDW weight groups");
        Reject(() => MdwFile.Read(weights[..^1]));
        var wave = SaintCoinach.Sound.WaveAudio.WrapPcm16([0, 1, 2, 3], 2, 44100);
        var info = SaintCoinach.Sound.WaveAudio.ReadPcm(wave);
        Check(
            info.Length == 4 && info.Channels == 2 && info.SampleRate == 44100 && wave[47] == 3,
            "SCD PCM16"
        );
        Reject(() => SaintCoinach.Sound.WaveAudio.WrapPcm16([1, 2], 2, 44100));
        // Predictor 3 uses 3/4 of the last sample and 1/4 of the prior sample.
        // With a negative prediction Windows rounds down, even for a zero residual.
        var adpcm = SaintCoinach.Sound.WaveAudio.WrapPcm16([3, 16, 0, 255, 255, 0, 0, 0], 1, 44100);
        adpcm[20] = 2;
        adpcm[32] = 8;
        adpcm[34] = 4;
        using (var decoded = new MemoryStream())
        {
            SaintCoinach
                .Sound.WaveAudio.DecodeAsync(adpcm, decoded, default)
                .GetAwaiter()
                .GetResult();
            var bytes = decoded.ToArray();
            var pcm = SaintCoinach.Sound.WaveAudio.ReadPcm(bytes);
            Check(
                pcm.Length == 8
                    && BitConverter.ToInt16(bytes, pcm.DataOffset + 4) == -1
                    && BitConverter.ToInt16(bytes, pcm.DataOffset + 6) == -1,
                "MS ADPCM negative prediction"
            );
        }
        // Ten silent MPEG-1 Layer III frames, 128 kbps, 44.1 kHz stereo.
        var mp3 = new byte[417 * 10];
        for (int j = 0; j < mp3.Length; j += 417)
        {
            mp3[j] = 0xff;
            mp3[j + 1] = 0xfb;
            mp3[j + 2] = 0x90;
            mp3[j + 3] = 0x64;
        }
        using (var decoded = new MemoryStream())
        {
            SaintCoinach
                .Sound.WaveAudio.DecodeAsync(mp3, decoded, default)
                .GetAwaiter()
                .GetResult();
            var audio = SaintCoinach.Sound.WaveAudio.ReadPcm(decoded.ToArray());
            Check(
                audio.Channels == 2 && audio.SampleRate == 44100 && audio.Length > 0,
                "MP3 preview"
            );
        }
        // Mono ATRAC9 in WAVE_FORMAT_EXTENSIBLE. One 64-byte frame, 256 samples.
        var at9 = new byte[164];
        using (var writer = new BinaryWriter(new MemoryStream(at9)))
        {
            writer.Write("RIFF"u8);
            writer.Write(156);
            writer.Write("WAVEfmt "u8);
            writer.Write(52);
            writer.Write((ushort)0xfffe);
            writer.Write((ushort)1);
            writer.Write(48000);
            writer.Write(12000);
            writer.Write((ushort)64);
            writer.Write((ushort)0);
            writer.Write((ushort)34);
            writer.Write((ushort)256);
            writer.Write(4);
            writer.Write(new Guid("47e142d2-36ba-4d8d-88fc-61654f8c836c").ToByteArray());
            writer.Write(1);
            writer.Write(new byte[] { 0xfe, 0x70, 7, 0xe0 });
            writer.Write(0);
            writer.Write("fact"u8);
            writer.Write(12);
            writer.Write(256);
            writer.Write(0);
            writer.Write(0);
            writer.Write("data"u8);
            writer.Write(64);
            at9[101] = 2;
            at9[104] = 4;
        }
        using (var decoded = new MemoryStream())
        {
            SaintCoinach
                .Sound.WaveAudio.DecodeAsync(at9, decoded, default)
                .GetAwaiter()
                .GetResult();
            var audio = SaintCoinach.Sound.WaveAudio.ReadPcm(decoded.ToArray());
            Check(
                audio.Channels == 1 && audio.SampleRate == 48000 && audio.Length == 512,
                "ATRAC9 preview"
            );
        }
        var terrain = new byte[56];
        terrain[4] = 1;
        terrain[8] = 32;
        terrain[52] = terrain[53] = 255;
        var map = TeraFile.Read(terrain);
        Check(map.Position(map.Plates.Single()).X == -16, "TERA signed coordinate");
        Reject(() => TeraFile.Read(terrain[..^1]));
    }

    // One temporary container names a remembered binding and two raw QsTransforms.
    static byte[] InterleavedPap()
    {
        using var buffer = new MemoryStream();
        using var w = new BinaryWriter(buffer);
        void Number(int value) => w.Write(checked((byte)(value * 2)));
        void Text(string name)
        {
            Number(name.Length);
            w.Write(Encoding.ASCII.GetBytes(name));
        }
        void Class(string name, int count)
        {
            Number(2);
            Text(name);
            Number(0);
            Number(0);
            Number(count);
        }
        void Field(string name, int type, string? target = null)
        {
            Text(name);
            Number(type);
            if (target != null)
                Text(target);
        }
        w.Write("pap "u8);
        w.Write(new byte[22]);
        w.Write(0xd011facecab00d1eUL);
        Number(1);
        Number(3);
        Class("hkaAnimationContainer", 1);
        Field("bindings", 0x18, "hkaAnimationBinding");
        Class("hkaAnimationBinding", 3);
        Field("originalSkeletonName", 10);
        Field("animation", 8, "hkaAnimation");
        Field("transformTrackToBoneIndices", 0x12);
        Class("hkaInterleavedUncompressedAnimation", 3);
        Field("duration", 3);
        Field("numberOfTransformTracks", 2);
        Field("transforms", 0x16);
        Number(3);
        Number(1);
        w.Write((byte)1);
        Number(1);
        Number(1);
        Number(4);
        Number(2);
        w.Write((byte)7);
        Text("tester");
        Number(2);
        Number(1);
        Number(4);
        Number(5);
        Number(4);
        Number(3);
        w.Write((byte)7);
        w.Write(1f);
        Number(1);
        Number(2);
        foreach (float x in new[] { 1f, 3f })
        foreach (float v in new[] { x, 0, 0, 0, 0, 0, 0, 1, 1, 1, 1, 0 })
            w.Write(v);
        Number(7);
        buffer.Position = 14;
        w.Write(26);
        w.Write(26);
        w.Write((int)buffer.Length);
        return buffer.ToArray();
    }
}
