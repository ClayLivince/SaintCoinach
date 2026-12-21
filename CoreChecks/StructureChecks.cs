using System.Security.Cryptography;
using System.Text.Json;
using SaintCoinach.Inspection;

internal static class StructureChecks
{
    static void Check(bool ok, string message)
    {
        if (!ok)
            throw new InvalidDataException(message);
    }

    static void Reject(Action read)
    {
        try
        {
            read();
        }
        catch (InvalidDataException)
        {
            return;
        }
        throw new Exception("Invalid asset accepted");
    }

    public static void Run()
    {
        ParserChecks.Run();
        var a = new byte[128];
        void Put(int p, int n) => BitConverter.TryWriteBytes(a.AsSpan(p), n);
        void Item(int p, string tag, int size)
        {
            System.Text.Encoding.ASCII.GetBytes(tag, a.AsSpan(p));
            Put(p + 4, size);
        }
        Item(0, "TMLB", 128);
        Put(8, 4);
        Item(12, "TMAL", 16);
        Put(20, 72);
        Put(24, 1);
        Item(28, "TMAC", 28);
        Put(36, 1);
        Put(48, 58);
        Put(52, 1);
        Item(56, "TMTR", 24);
        Put(64, 2 + (7 << 16));
        Put(68, 32);
        Put(72, 2);
        Put(76, 36);
        Item(80, "C999", 12);
        Put(88, 3 + (4 << 16));
        Put(92, 1 + (2 << 16));
        Put(96, 3 + (3 << 16));
        Put(104, 1);
        Put(108, 17);
        var doc = TmbFile.Read(a);
        var links = doc.Reachable().ToArray();
        Check(
            links.Length == 2
                && links[0].Track.Time == 7
                && links[0].Command.Time == 4
                && links[0].Track.Conditions.Single().Operation == 17
                && links[0].Command.Instruction == null,
            "Reference graph"
        );
        Reject(() => TmbFile.Read(a[..127]));
        Put(72, int.MaxValue);
        Reject(() => TmbFile.Read(a));
        Put(72, 2);
        Put(68, 64);
        Reject(() => TmbFile.Read(a));
        Put(68, 32);
        var cut = new byte[156];
        "CUTB"u8.CopyTo(cut);
        cut[8] = 1;
        "CTTL"u8.CopyTo(cut.AsSpan(12));
        cut[20] = 8;
        cut[24] = 127;
        a.CopyTo(cut, 28);
        var truncated = CutbFile.Read(cut);
        Check(
            truncated.Nodes.Single().Content is CutsceneContent.InvalidTimeline,
            "Truncated CTTL"
        );
        cut[24] = 129;
        Reject(() => CutbFile.Read(cut));
        var curve = new TimelineCurve(
            0,
            1,
            0,
            2,
            [new(false, 0, .5f, 0, 0, 2), new(false, 2, 0, 4, 0, 0)]
        );
        Check(curve.Sample(1) == 2.5f && curve.Sample(-1) == 0 && curve.Sample(2) == 4, "Hermite");
        curve.Keys[0] = curve.Keys[0] with { Linear = true };
        Check(curve.Sample(1) == 2, "Linear");
        var cycle = new TimelineItem("TMFC", 0, default)
        {
            Curves = [curve, curve with { Target = 2, Parent = 1 }],
        };
        Reject(() => cycle.Ancestors(1).ToArray());
        var missingParent = cycle with { Curves = [curve with { Parent = 249 }] };
        Reject(() => missingParent.Ancestors(1).ToArray());
        Reject(() => missingParent.Ancestors(249).ToArray());
        Check(
            new TimelineCurve(0, 0, 0, null, [new(false, 3, 0, 42, 0, 0)]).Sample(9) == 42,
            "Singleton curve"
        );
        Check(
            new TimelineCurve(
                0,
                0,
                0,
                null,
                [new(false, 3, 0, 1, 0, 0), new(false, 3, 0, 2, 0, 0)]
            ).Sample(3) == 2,
            "Duplicate time"
        );
        var pap = new byte[141];
        "pap "u8.CopyTo(pap);
        pap[8] = 2;
        pap[14] = 32;
        pap[18] = 112;
        pap[22] = 113;
        "TMLB"u8.CopyTo(pap.AsSpan(113));
        pap[117] = 13;
        pap[126] = pap[127] = pap[128] = 0xcc;
        "TMLB"u8.CopyTo(pap.AsSpan(129));
        pap[133] = 12;
        Check(
            AssetInspector
                .PapTimelines(pap)
                .Select(t => t.Read().Data.Length)
                .SequenceEqual([13, 12]),
            "PAP relative alignment"
        );
        var sparse = new byte[160 * 16];
        sparse[0] = 5;
        sparse[8] = 1;
        sparse[1280] = 3;
        var table = new EquipmentFile(sparse);
        Check(
            table.Gimmick(0).Enabled && !table.Gimmick(160).Enabled && table.Gimmick(320).Animated,
            "Sparse equipment"
        );
        Check((ulong)table.Flags(160) == 0x3fe00070603f00, "Missing EQP block");
        var imc = new SaintCoinach.Graphics.ImcVariant
        {
            MaterialId = 1,
            DecalId = 2,
            PartVisibilityMask = 0x1234,
            MaterialAnimationFlags = 0x76,
        };
        Check(
            imc.MaterialId == 1
                && imc.DecalId == 2
                && imc.AttributeMask == 0x234
                && imc.SoundId == 4
                && imc.MaterialAnimationId == 6,
            "IMC bit fields"
        );
        var patch = new byte[24];
        Convert.FromHexString("915A4950415443480D0A1A0A").CopyTo(patch, 0);
        "EOF_"u8.CopyTo(patch.AsSpan(16));
        Check(PatchFile.Read(patch).Single().Tag == "EOF_", "Local patch");
        Reject(() => PatchFile.Read(patch[..23]).ToArray());
        var header = new byte[96];
        patch[12..].CopyTo(header, 84);
        patch[..12].CopyTo(header, 0);
        header[15] = 60;
        "FHDR"u8.CopyTo(header.AsSpan(16));
        header[22] = 3;
        "DIFF"u8.CopyTo(header.AsSpan(24));
        header[43] = 2;
        header[47] = 1;
        header[79] = 7;
        var metadata = PatchFile.Read(header).ToArray()[0];
        Check(
            metadata.Record is PatchHeader { Counters: { DeletedBytes: 4294967298UL, File: 7 } },
            "ZiPatch typed header"
        );
        var description = metadata.Description;
        Check(
            description.Contains("4294967298") && description.EndsWith("file 7"),
            "Patch v3 word order"
        );
        var linksFile = new byte[84];
        "CUTB"u8.CopyTo(linksFile);
        linksFile[8] = 1;
        "CTCB"u8.CopyTo(linksFile.AsSpan(12));
        linksFile[20] = 8;
        linksFile[28] = 56;
        linksFile[44] = 24;
        linksFile[48] = 1; // one outgoing route
        linksFile[52] = 16;
        linksFile[60] = 28;
        linksFile[64] = 1;
        linksFile[80] = 7;
        Check(
            CutbFile.Read(linksFile).Nodes[0].Content is CutsceneContent.Links { Items: var rows }
                && rows.Single() is { Kind: CutsceneLinkKind.Entry, Routes: [{ Targets: [7] }] },
            "CTCB link"
        );
        linksFile[44] = 25;
        Check(
            CutbFile.Read(linksFile).Nodes[0].Content is CutsceneContent.Unknown,
            "Unconfirmed CTCB layout"
        );
        Check(
            CutsceneSequence.PathFor(@"Cut\ffxiv\abc.cutb") == "cut/ffxiv/abc.cutb"
                && CutsceneSequence.PathFor("ffxiv/abc") == "cut/ffxiv/abc.cutb",
            "Cutscene path"
        );
        var mesh = new byte[76];
        mesh[4] = 1;
        mesh[56] = 1;
        mesh[58] = 1;
        mesh[64] = 255;
        mesh[65] = 255;
        mesh[74] = 5;
        BitConverter.TryWriteBytes(mesh.AsSpan(44), 1f);
        var node = SaintCoinach.Graphics.Pcb.CollisionFile.Read(mesh).Nodes.Single();
        Check(node.Vertices[0].X == 1 && node.Faces[0].Material == 5, "Packed PCB");
        mesh[4] = 0;
        mesh[58] = 0;
        mesh[60] = 1;
        Check(
            SaintCoinach
                .Graphics.Pcb.CollisionFile.Read(mesh)
                .Nodes.Single()
                .Faces.Single()
                .Material == 5,
            "Legacy PCB"
        );
        mesh[24] = 48;
        Reject(() => SaintCoinach.Graphics.Pcb.CollisionFile.Read(mesh));
        Reject(() => GgdFile.Read(new byte[80]));
        Reject(() => EnvironmentFile.Read(new byte[40]));
        Reject(() => DicFile.Read(new byte[32]));
        Reject(() => FacialParameter.Read(new byte[20]));
        Reject(() => ShaderSelectors.Read(new byte[24]));
        var rules = new byte[16 + 4 + 2048 + 128];
        rules[15] = 4;
        BitConverter.TryWriteBytes(rules.AsSpan(6), (ushort)2176);
        BitConverter.TryWriteBytes(rules.AsSpan(16), 0x53c);
        BitConverter.TryWriteBytes(rules.AsSpan(2068), 0x08030005);
        Check(MaterialColor.Read(rules)[0].Dye == new DyeRule(3, 1, 5), "Extended material dye");
        var indexed = new byte[258];
        indexed[5] = 2;
        BitConverter.TryWriteBytes(indexed.AsSpan(2), (Half)0.5f);
        Check(new StainColumn(2, indexed).Value(1).X == 0.5f, "Indexed STM");
        Check(
            new StainColumn(2, indexed).Value(254) == System.Numerics.Vector3.Zero,
            "STM index limit"
        );
        var palette = new Dictionary<uint, StainTemplate>
        {
            [3] = new(3, [new(6, new byte[] { 0, 60, 0, 56, 0, 52 })]),
        };
        var plain = new byte[2048];
        var colorRows = MaterialColor.Read(rules);
        Check(
            ReferenceEquals(plain, StainTemplate.Apply(plain, colorRows, palette, 1, 0)),
            "First dye channel isolated"
        );
        var dyed = StainTemplate.Apply(plain, colorRows, palette, 0, 1);
        Check(
            BitConverter.ToHalf(dyed, 0) == (Half)1 && BitConverter.ToHalf(plain, 0) == (Half)0,
            "Second dye and immutable source"
        );
    }

    public static void Sweep(string sqpack, string manifest)
    {
        using var packs = new SaintCoinach.IO.PackCollection(sqpack);
        var success = new List<string>();
        int missing = 0,
            failed = 0,
            placeholders = 0;
        foreach (var path in File.ReadLines(manifest).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            if (!packs.TryGetFile(path, out var file))
            {
                missing++;
                continue;
            }
            try
            {
                if (file is SaintCoinach.Graphics.ModelFile modelFile)
                {
                    var def = modelFile.GetModelDefinition();
                    foreach (var quality in def.AvailableQualities)
                    foreach (var mesh in def.GetModel(quality).Meshes)
                    foreach (var shape in def.Shapes)
                        _ = shape.Apply(mesh);
                    success.Add(".mdl");
                    continue;
                }
                if (
                    file is SaintCoinach.Imaging.ImageFile image
                    && path.EndsWith(".tex", StringComparison.OrdinalIgnoreCase)
                )
                {
                    var pixels = image.GetData();
                    var h = image.ImageHeader;
                    for (int mip = 0; mip < Math.Min(13, h.MipCount); mip++)
                        Check(h.MipData(pixels, mip).Length > 0, "Empty mip");
                    success.Add(".tex");
                    continue;
                }
                if (path.EndsWith(".scd", StringComparison.OrdinalIgnoreCase))
                {
                    var audio = file.GetData();
                    if (
                        audio.Length == 0
                        || audio is [0x20]
                        || audio.Length == 16 && audio.All(x => x == 0)
                    )
                    {
                        Console.WriteLine($"Placeholder: {path} ({audio.Length} bytes)");
                        placeholders++;
                        continue;
                    }
                    var sound = new SaintCoinach.Sound.ScdFile(file);
                    Check(sound.Markers.Length == sound.Entries.Length, "SCD marker slots");
                    success.Add(".scd");
                    continue;
                }
                var bytes = AssetData.Extract(file);
                if (
                    bytes.Length == 0
                    || bytes is [0] && path.EndsWith(".png", StringComparison.OrdinalIgnoreCase)
                )
                {
                    Console.WriteLine($"Placeholder: {path} ({bytes.Length} bytes)");
                    placeholders++;
                    continue;
                }
                if (path.EndsWith(".sklb", StringComparison.OrdinalIgnoreCase))
                {
                    var rig = SaintCoinach.Graphics.SklbFile.Read(bytes).ReadRig();
                    Check(rig.WorldPose().Length == rig.Bones.Length, "SKLB rest pose");
                }
                if (path.EndsWith(".pap", StringComparison.OrdinalIgnoreCase))
                {
                    var header = SaintCoinach.Graphics.PapFile.ReadHeader(bytes);
                    var bindings = SaintCoinach.Graphics.PapFile.ReadBindings(bytes);
                    if (header.IsLegacy)
                    {
                        Check(bindings.Length == 1, "Legacy PAP binding count");
                        var selected = SaintCoinach.Graphics.Preview.Motion.SelectRig(
                            packs,
                            bytes,
                            path
                        );
                        if (path.StartsWith("chara/monster/", StringComparison.OrdinalIgnoreCase))
                            Check(
                                selected.Skeleton.StartsWith(
                                    "chara/monster/" + path.Split('/')[2] + "/",
                                    StringComparison.OrdinalIgnoreCase
                                ),
                                "Legacy monster PAP path"
                            );
                    }
                    foreach (var binding in bindings)
                    foreach (float time in new[] { 0f, binding.Duration * .5f, binding.Duration })
                        Check(binding.Sample(time).Length == binding.Bones.Length, "PAP tracks");
                }
                if (Path.GetExtension(path).ToLowerInvariant() is ".sgb" or ".lgb" or ".lvb")
                {
                    var scene = LayoutFile.Read(bytes);
                    foreach (var group in scene.Groups)
                    foreach (var layer in group.Layers)
                    foreach (var obj in layer.Objects)
                    {
                        var instance = obj.Read();
                        Check(
                            instance.Diagnostic == null,
                            $"Instance {instance.Kind} at {obj.Offset:X} {instance.Diagnostic}"
                        );
                    }
                    _ = scene.Timelines();
                    var handlers = scene.Handlers();
                    if (!handlers.LegacyBlock.IsEmpty)
                        Console.WriteLine(
                            $"Legacy handler block {handlers.LegacyBlock.Length} bytes in {path}"
                        );
                    Check(
                        handlers.Diagnostics.Length == 0,
                        handlers.Diagnostics.FirstOrDefault() ?? "Scene handler"
                    );
                }
                if (path.EndsWith(".shpk", StringComparison.OrdinalIgnoreCase))
                {
                    var header = new SaintCoinach.Graphics.ShPk.ShPkHeader(bytes);
                    Check(
                        header.Package.Programs.Length == header.ShaderHeaders.Count,
                        "SHPK stages"
                    );
                    foreach (var parameter in header.ParameterHeaders)
                        Check(
                            parameter.NameOffset >= 0
                                && parameter.NameOffset
                                    <= bytes.Length
                                        - header.ParameterListOffset
                                        - parameter.NameLength,
                            "SHPK name"
                        );
                }
                if (path.EndsWith(".avfx", StringComparison.OrdinalIgnoreCase))
                {
                    var effect = AvfxFile.Read(bytes);
                    foreach (var model in effect.Models)
                        Check(model.Vertices != null, "AVFX vertex stream");
                    foreach (var timeline in effect.Timelines)
                        _ = timeline.Clips().ToArray();
                }
                var nodes = AssetInspector.Inspect(path, bytes, default);
                Check(
                    nodes is { Length: > 0 } && !nodes[0].Title.StartsWith("Incomplete"),
                    nodes?.FirstOrDefault()?.Title
                        ?? $"No inspector ({bytes.Length} bytes, {Convert.ToHexString(bytes.AsSpan(0, Math.Min(16, bytes.Length)))})"
                );
                foreach (var node in nodes)
                foreach (var child in node.Children?.Invoke().Take(3) ?? [])
                    _ = child.Children?.Invoke().Take(1).ToArray();
                success.Add(Path.GetExtension(path).ToLowerInvariant());
            }
            catch (Exception e) when (e is not OutOfMemoryException)
            {
                Console.WriteLine($"{path} {e.Message}");
                failed++;
            }
        }
        Console.WriteLine(
            string.Join(
                " ",
                success.CountBy(x => x).OrderBy(x => x.Key).Select(x => $"{x.Key}={x.Value}")
            )
        );
        Console.WriteLine(
            $"Inspected {success.Count} assets in {success.Distinct().Count()} formats, {missing} missing, {placeholders} placeholders, {failed} failures"
        );
        Check(success.Count > 0 && failed == 0, "Asset inspection failed");
    }

    public static void Samples(string directory, string summary)
    {
        Run();
        using var json = JsonDocument.Parse(File.ReadAllBytes(summary));
        var root = json.RootElement;
        var nodes = new List<CutsceneNode>();
        foreach (var sample in root.GetProperty("samples").EnumerateArray())
        {
            int index = sample.GetProperty("index").GetInt32();
            var data = File.ReadAllBytes(Path.Combine(directory, $"{index}.bin"));
            Check(
                Convert.ToHexStringLower(SHA256.HashData(data))
                    == sample.GetProperty("sha256").GetString(),
                "Sample mismatch"
            );
            var cut = CutbFile.Read(data);
            Check(cut.Nodes.Length == sample.GetProperty("nodes").GetInt32(), "Node count");
            nodes.AddRange(cut.Nodes);
            var sequence = new CutsceneSequence(cut);
            Check(sequence.TimelineErrors.Length == 0, "Unexpected timeline errors");
            if (index == 0)
                CutsceneChecks.VerifyTimelineIsolation(data);
            if (index == 1)
                CutsceneChecks.VerifyWeaponVisibility(sequence);
            Check(
                sequence.UsesControlGraph
                    && sequence
                        .Commands.Where(command =>
                            sequence.Segments.Any(segment => segment.Node == command.Node)
                        )
                        .Sum(c => c.References) == sequence.Cues.Length,
                "Command census"
            );
            foreach (var camera in sequence.Shots)
                _ = sequence.CameraAt(camera.Start);
            if (index == 0)
            {
                Check(
                    sequence.LevelPath == "bg/ffxiv/fst_f1/fld/f1f3/level/f1f3.lvb"
                        && sequence.Duration == 1080
                        && sequence.Segments.Count(segment => segment.Start == 30) == 2,
                    "Scene"
                );
                var actor = sequence.Participants.Single(p => p.Id == 4278190082u);
                Check(
                    sequence.ActorAt(actor, 822).Opacity == 1
                        && sequence.ActorAt(actor, 820).Opacity == 0
                        && sequence.ActorAt(actor, 240).Opacity == 1
                        && sequence.ActorAt(actor, 10).Opacity == 0,
                    "Visibility seek"
                );
                Check(
                    sequence.Tracks.Effects.Length == 1 && sequence.Tracks.Effects[0].Start == 224,
                    "Effect cue"
                );
                Check(sequence.Tracks.Motions.Count(m => m.Face) == 6, "Face track");
                Check(
                    Math.Abs(sequence.CameraAt(40)!.VerticalFov * 180 / Math.PI - 26.27) < .01,
                    "Camera lens"
                );
                Check(
                    sequence.Shots.Length == 7
                        && sequence.ShotAt(sequence.Shots[0].Start - 1) == null,
                    "Before shots"
                );
                foreach (var shot in sequence.Shots)
                {
                    Check(
                        sequence.ShotAt(shot.Start) == shot
                            && sequence.ShotAt(shot.Start - 1) != shot,
                        "Shot boundary"
                    );
                    var pose = sequence.CameraAt(shot.Start);
                    Check(
                        pose != null
                            && float.IsFinite(pose.View.M11)
                            && pose == sequence.CameraAt(shot.Start),
                        "Seek"
                    );
                    Console.WriteLine(
                        $"Camera {shot.Start} {pose.Eye} {pose.VerticalFov * 180 / MathF.PI:F2} deg"
                    );
                }
                Check(sequence.ShotAt(sequence.Duration) == sequence.Shots[^1], "Hold");
            }
            if (index == 0)
            {
                Check(
                    cut.Nodes.Select(x => x.Content)
                        .OfType<CutsceneScene>()
                        .Single()
                        .Level.EndsWith("/f1f3"),
                    "Level"
                );
                var shots = cut
                    .Nodes.Select(x => x.Content)
                    .OfType<CutsceneContent.Timeline>()
                    .Select(n => n.File)
                    .SelectMany(t =>
                        t.Items.Where(x => x.Tag == "C004")
                            .Select(x =>
                                (
                                    Shot: x,
                                    Set: t.Items.Single(y =>
                                        y.Tag == "TMFC"
                                        && y.Id == ((TimelineCommand.Camera)x.Instruction!).CurveId
                                    )
                                )
                            )
                    );
                Check(shots.Count() == 7, "Shot count");
                foreach (var (shot, set) in shots)
                {
                    var lens = set.Curves.First(c => c.Target == 255 && c.Channel == 52);
                    Check(shot.Duration > 0 && lens.Sample(0) > 0, "Camera");
                    foreach (var c in set.Curves)
                        _ = set.Ancestors(c.Target).ToArray();
                    Console.WriteLine(
                        $"Shot {shot.Id}: {shot.Duration} frames, {lens.Sample(0)} mm"
                    );
                }
            }
        }
        void Counts(string key, IEnumerable<string> tags)
        {
            var actual = tags.CountBy(x => x).ToDictionary();
            foreach (var pair in root.GetProperty(key).EnumerateObject())
                Check(actual.Remove(pair.Name, out int n) && n == pair.Value.GetInt32(), pair.Name);
            Check(actual.Count == 0, key);
        }
        Counts("nodes", nodes.Select(x => x.Tag));
        var timelines = nodes
            .Select(n => n.Content)
            .OfType<CutsceneContent.Timeline>()
            .Select(n => n.File)
            .ToArray();
        var items = timelines.SelectMany(t => t.Items).ToArray();
        Counts("items", items.Select(x => x.Tag));
        Check(items.Count(x => x.Tag == "C049") == 59, "Effect command count");
        Check(
            items.Count(x => x.ConditionOffset != 0)
                == root.GetProperty("condition_offsets").GetInt32(),
            "Conditions"
        );
        Console.WriteLine(
            $"{timelines.Length} timelines, {items.Length} items, {timelines.Sum(t => t.Reachable().Count())} reachable references"
        );
        Console.WriteLine(
            "Unknown commands: "
                + string.Join(
                    ",",
                    items
                        .Where(x => x.IsCommand && x.Instruction == null)
                        .Select(x => x.Tag)
                        .Distinct()
                )
        );
        var env = EnvironmentFile.Read(
            File.ReadAllBytes(Path.Combine(directory, "genv_f1f3.envb"))
        );
        Check(env.Weather.Length == 7, "Weather");
        Check(env.Weather.Select(w => w.SkyPath()).Distinct().Count() == 6, "Sky count");
        foreach (var weather in env.Weather)
        {
            var midnight = weather.Sample<EnvironmentData.GlobalLighting>(
                EnvironmentKind.GlobalLighting,
                0
            )!;
            var repeated = weather.Sample<EnvironmentData.GlobalLighting>(
                EnvironmentKind.GlobalLighting,
                86400
            )!;
            Check(
                midnight == repeated
                    && midnight.Color(k => k.MoonlightColor)
                        == repeated.Color(k => k.MoonlightColor),
                "Midnight"
            );
            Check(
                weather.Sample<EnvironmentData.VerticalFog>(EnvironmentKind.VerticalFog, -60)
                    == weather.Sample<EnvironmentData.VerticalFog>(
                        EnvironmentKind.VerticalFog,
                        86340
                    ),
                "Previous day"
            );
        }
        var day = new WeatherProfile(
            0,
            86400,
            0,
            0,
            "",
            "",
            [
                new(
                    EnvironmentKind.Cloud,
                    [
                        new(
                            0,
                            3600,
                            new EnvironmentData.Cloud { MainIntensity = 2f, MainCloud = 2 }
                        ),
                        new(
                            0,
                            82800,
                            new EnvironmentData.Cloud { MainIntensity = 4f, MainCloud = 1 }
                        ),
                    ]
                ),
            ]
        );
        var midnightCloud = day.Sample<EnvironmentData.Cloud>(EnvironmentKind.Cloud, 0)!;
        Check(
            midnightCloud.Scalar(k => k.MainIntensity) == 3 && midnightCloud.Before.MainCloud == 1,
            "Wrapped interpolation"
        );
        Console.WriteLine(
            $"Weather {env.Weather.Length}, sets {env.Weather.Sum(w => w.Sets.Length)}"
        );
    }
}
