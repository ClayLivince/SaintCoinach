using SaintCoinach.Ex;
using SaintCoinach.Graphics;
using SaintCoinach.Graphics.Effect;
using SaintCoinach.Graphics.Preview;
using SaintCoinach.Inspection;
using SaintCoinach.Sound;
using ARealmReversed = SaintCoinach.ARealmReversed;
using Xiv = SaintCoinach.Xiv;

internal static class AssetChecks
{
    public static void Run(string sqpack)
    {
        StructureChecks.Run();
        static void Require(bool ok, string message)
        {
            if (!ok)
                throw new InvalidDataException(message);
        }

        Require(
            !typeof(PapFile)
                .Assembly.GetReferencedAssemblies()
                .Any(a =>
                    a.Name == "Godbert"
                    || a.Name.StartsWith("Avalonia")
                    || a.Name.StartsWith("SharpDX")
                ),
            "Unexpected UI dependency"
        );

        // A padded table, a signed clip index and adjacent face flags.
        var pap = new byte[128];
        "pap "u8.CopyTo(pap);
        pap[8] = 2;
        pap[14] = 32;
        pap[18] = 112;
        pap[22] = 128;
        "sample"u8.CopyTo(pap.AsSpan(32));
        pap[66] = pap[67] = 255;
        pap[68] = 1;
        pap[106] = 7;
        pap[108] = 1;
        Require(
            PapFile.ReadClips(pap)
                is [{ Name: "sample", Index: -1, IsFace: true }, { Index: 7, IsFace: true }],
            "PAP field widths"
        );
        Require(!PapFile.CanPlay(pap[..127]), "Truncated PAP accepted");
        pap[14]++;
        Require(!PapFile.CanPlay(pap), "Overlapping PAP sections accepted");

        var skeleton = new byte[65540];
        "blks0031"u8.CopyTo(skeleton);
        skeleton[14] = 1;
        Require(SklbFile.ReadHavokOffset(skeleton) == 65536, "SKLB offset truncated");

        using (
            var game = ARealmReversed.OpenLocal(
                null,
                SaintCoinach.Ex.Language.None,
                new GameClient(sqpack)
            )
        )
        {
            var actions = game.GameData.GetSheet<Xiv.Action>();
            var actionRow = actions[9];
            Require(
                ReferenceEquals(actions, game.Tables.Action)
                    && ReferenceEquals(actions, game.GameData.TryGetSheet<Xiv.Action>())
                    && actionRow.Source.AsRow<Xiv.Action>()?.RowId == 9
                    && actionRow.Source.AsRow<Xiv.Item>() == null,
                "Typed sheet cache or linked row type"
            );
            Require(
                actionRow.AnimationEndId > 0
                    && actionRow.AnimationEndId == actionRow.AnimationEnd?.RowId
                    && actions
                        .LookupAll(actionRow.AnimationEndId, nameof(Xiv.Action.AnimationEnd))
                        .Any(row => row.RowId == 9),
                "Raw timeline key and reverse index"
            );
            var links = game.GameData.GetSubrowSheet<Xiv.GatheringItemPoint>();
            var point = links.First(x => x.GatheringPointId > 0);
            Require(
                links.LookupAll(point.RowId).Any(row => row.SubId == point.SubId)
                    && links
                        .LookupAll(
                            point.GatheringPointId,
                            nameof(Xiv.GatheringItemPoint.GatheringPoint)
                        )
                        .Any(row => row.RowId == point.RowId && row.SubId == point.SubId),
                "Subrow lookup returned a parent or lost the subkey"
            );
            var builder = new CharacterBuilder(game.GameData);
            var npc = game
                .GameData.GetSheet<Xiv.ENpcBase>()
                .First(x =>
                    x.RaceId is >= 1 and <= 8 && x.TribeId > 0 && x.NpcEquipId is > 0 and < 65535
                );
            var preset = builder.Import(new NpcChoice(npc.RowId, ""));
            Require(
                preset.Race == npc.RaceId
                    && preset.Tribe == npc.TribeId
                    && preset.Parameters[nameof(npc.NpcEquip)] == npc.NpcEquipId,
                "Typed NPC appearance"
            );
            var excel = game.GameData.Reader;
            Require(
                excel.SheetNameFromPath("exd/item_0_en.exd") == "Item"
                    && excel.SheetNameFromPath("exd/item.exh") == "Item"
                    && excel.SheetNameFromPath("exd/item_extra.exd") == null
                    && excel.SheetNameFromPath("exd/item_0_bad.exd") == null,
                "Sheet path resolution"
            );
            var bound = game.GameData.GetSheet<Xiv.SpecialShop>().Definition;
            var raw = game.GameData.GetRawSheet<Xiv.SpecialShop>();
            var serializer = new SheetJson(
                bound.Fields.Select(name => (bound.GetColumnIndex(name), name))
            );
            var json = serializer.Row(raw, (raw.Keys.First(), null), default);
            Require(
                json.Any(x => x.Value is System.Text.Json.Nodes.JsonArray),
                "Missing structured shop fields"
            );
            var sequence = new ActionTimelineResolver(game.GameData).ResolveAction(9);
            Require(
                sequence.Any(c => c.IsMotion && c.Timing != null) && sequence.Any(c => c.IsEffect),
                "Action 9 without a path feed"
            );
            var resolver = new ActionTimelineResolver(game.GameData);
            foreach (int id in new[] { 141, 41473 })
            {
                var action = resolver.ResolveAction(id);
                Console.WriteLine(
                    $"Action {id}: {action.Length} clips, {action.Count(x => x.IsMotion)} motion, {action.Count(x => x.IsEffect)} effects"
                );
            }
            Console.WriteLine("Structured shops and action timelines OK");
        }

        var temp = Directory.CreateTempSubdirectory("sc-variant-");
        try
        {
            var directory = temp.CreateSubdirectory("ffxiv");
            foreach (var ext in new[] { "index", "index2" })
                File.Copy(
                    Path.Combine(sqpack, "ffxiv", "0a0000.win32." + ext),
                    Path.Combine(directory.FullName, "0a0000.win32.d." + ext)
                );
            using var variants = new SaintCoinach.IO.PackCollection(temp.FullName);
            var variant = variants.GetPack("exd/item.exh");
            Require(
                variant.DVariant
                    && variant.TryConfirmPath("exd/item.exh", out _, out var proof)
                    && proof == "both",
                "Variant-only EXD index pair"
            );
        }
        finally
        {
            temp.Delete(true);
        }

        using var packs = new SaintCoinach.IO.PackCollection(sqpack);
        const string path = "chara/human/c0101/animation/a0001/bt_common/resident/idle.pap";
        var file = (SaintCoinach.IO.FileDefault)packs.GetFile(path);
        var data = file.GetData();
        var clips = PapFile.ReadClips(data);
        Require(
            clips.Length > 0 && clips.SequenceEqual(PapFile.ReadClipIndex(file)),
            "PAP prefix mismatch"
        );
        var full = new PapFile(file);
        Require(
            full.Animations.Select(c => (c.Name, c.Index, c.IsFace))
                .SequenceEqual(clips.Select(c => (c.Name, (int)c.Index, c.IsFace))),
            "PAP object mismatch"
        );
        var (sk, models) = Motion.Defaults(data);
        var f = (ModelFile)packs.GetFile(models.Split(" + ")[0]);
        var model = AssetData.Extract(f);
        Require(
            BitConverter.ToUInt32(model) == f.Version
                && model[64] is > 0 and <= 3
                && BitConverter.ToUInt32(model, 16)
                    == 68 + f.GetPart(0).Length + f.GetPart(1).Length,
            "MDL layout"
        );
        var rig = new SklbFile(packs.GetFile(sk));
        Require(rig.HavokData.Length > 0, sk);
        var motion = new Motion(
            packs,
            data,
            clips.First(c => c.Index >= 0).Index,
            sk,
            models,
            default
        );
        motion.Sample(motion.Duration / 2);
        Require(motion.Scene.Triangles > 0, "Empty motion mesh");
        var effect = new Effect(
            packs,
            packs.GetFile("vfx/ws/wsw_fastblade/eff/wsw_fast1t0m.avfx").GetData(),
            default
        );
        effect.Build(effect.Duration / 2, System.Numerics.Matrix4x4.Identity);
        Require(effect.HasModels && effect.Used > 0, "AVFX mesh missing");
        var uld = packs.GetFile("ui/uld/dtr.uld").GetData();
        Require(UldPage.Read(uld).Any(page => page.Parts.Length > 0), "Empty ULD");
        Require(AssetInspector.Inspect(path, data, default) is { Length: > 1 }, "PAP inspection");
        foreach (byte packId in new byte[] { 12, 7 })
        {
            var pack = packs.GetPack(new SaintCoinach.IO.PackIdentifier(packId, 0, 0));
            var source = (SaintCoinach.IO.IndexSource)pack.Source;
            bool tested = false;
            foreach (var (dir, folder) in source.Index.Directories)
            {
                foreach (var (key, item) in folder.Files)
                {
                    if (item.IsCollision)
                        continue;
                    var audio = source.GetFile(dir, key);
                    if (
                        audio.CommonHeader.Length > 12000000
                        || AssetData.Identify(audio.GetData()) != AssetKind.Scd
                    )
                        continue;
                    var entry = new ScdFile(audio).Entries.FirstOrDefault(e => e != null);
                    if (entry == null)
                        continue;
                    using var wav = new MemoryStream();
                    WaveAudio
                        .DecodeAsync(entry.GetDecoded(), wav, default)
                        .GetAwaiter()
                        .GetResult();
                    var pcm = WaveAudio.ReadPcm(wav.ToArray());
                    Require(
                        pcm.Length > 0 && pcm.SampleRate > 0 && pcm.Channels > 0,
                        "Invalid PCM"
                    );
                    Console.WriteLine(
                        $"{entry.Header.Codec} -> {pcm.Channels}ch {pcm.SampleRate} Hz"
                    );
                    tested = true;
                    break;
                }
                if (tested)
                    break;
            }
            Require(tested, $"No SCD sample in pack {packId}");
        }
        Console.WriteLine(
            $"Asset checks passed, {clips.Length} clips, {motion.Scene.Triangles} triangles, {effect.Used} effect floats"
        );
    }
}
