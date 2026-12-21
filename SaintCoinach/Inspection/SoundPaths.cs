#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Threading;
using SaintCoinach.Ex;
using SaintCoinach.IO;

namespace SaintCoinach.Inspection;

public sealed record MusicReference(string Path, int RowId, string Name, bool Orchestrion);

public enum MusicPeriod
{
    Default,
    Day,
    Night,
    Battle,
    Dawn,
    Dusk,
}

public sealed record MapMusic(int MusicId, string Place, MusicPeriod Period);

public enum VoiceFamily
{
    Line,
    Emote,
    Battle,
    Other,
}

public readonly record struct VoiceInfo(VoiceFamily Family, string Language);

public static class SoundPaths
{
    static readonly string[] Languages =
    [
        "ja",
        "en",
        "de",
        "fr",
        "chs",
        "cht",
        "tc",
        "ko",
        "kr",
        "chn",
        "krn",
        "kor",
    ];
    public static readonly IReadOnlyDictionary<uint, string> VoiceFolders = new[]
    {
        "vo_battle",
        "vo_emote",
        "vo_line",
    }
        .SelectMany(family =>
            Languages
                .Prepend("")
                .Select(language =>
                    "sound/voice/" + family + (language.Length == 0 ? "" : "_" + language)
                )
        )
        .ToDictionary(Hash.Compute);

    public static IEnumerable<MapMusic> MapAssignments(ExCollection game)
    {
        var situations = game.GetSheet<Xiv.BGMSituation>();
        var switches = game.GetSubrowSheet<Xiv.BGMSwitch>()
            .ToLookup(row => row.RowId, row => row.BGMId);
        var mapNames = game.GetSheet<Xiv.Map>()
            .Where(map => map.TerritoryTypeId > 0)
            .ToLookup(map => map.TerritoryTypeId, map => map.PlaceName?.Name.ToString());
        foreach (var territory in game.GetSheet<Xiv.TerritoryType>())
        {
            int key = territory.BGMId;
            if (key <= 0)
                continue;
            var places = mapNames[territory.RowId]
                .Append(territory.PlaceName?.Name.ToString())
                .Where(name => !string.IsNullOrWhiteSpace(name))
                .Distinct()
                .ToArray();
            foreach (var id in switches.Contains(key) ? switches[key].Distinct() : new[] { key })
            {
                if (id <= 0)
                    continue;
                var situation = situations.GetOrDefault(id);
                foreach (var place in places)
                {
                    if (situation == null)
                    {
                        yield return new(id, place!, MusicPeriod.Default);
                        continue;
                    }
                    if (situation.DaytimeIDId > 0)
                        yield return new(situation.DaytimeIDId, place!, MusicPeriod.Day);
                    if (situation.NightIDId > 0)
                        yield return new(situation.NightIDId, place!, MusicPeriod.Night);
                    if (situation.BattleIDId > 0)
                        yield return new(situation.BattleIDId, place!, MusicPeriod.Battle);
                    if (situation.DaybreakIDId > 0)
                        yield return new(situation.DaybreakIDId, place!, MusicPeriod.Dawn);
                    if (situation.TwilightIDId > 0)
                        yield return new(situation.TwilightIDId, place!, MusicPeriod.Dusk);
                }
            }
        }
    }

    public static VoiceInfo DescribeVoice(string path)
    {
        var parts = path.ToLowerInvariant().Split('/');
        var folder = parts.Length > 2 ? parts[2] : "";
        var family =
            folder.StartsWith("vo_line", StringComparison.Ordinal) ? VoiceFamily.Line
            : folder.StartsWith("vo_emote", StringComparison.Ordinal) ? VoiceFamily.Emote
            : folder.StartsWith("vo_battle", StringComparison.Ordinal) ? VoiceFamily.Battle
            : VoiceFamily.Other;
        string language = "";
        foreach (
            var component in new[] { System.IO.Path.GetFileNameWithoutExtension(parts[^1]), folder }
        )
        {
            var suffix = component[(component.LastIndexOf('_') + 1)..];
            if (!Languages.Contains(suffix))
                continue;
            language = suffix switch
            {
                "kr" or "krn" or "kor" => "ko",
                "chn" => "chs",
                "tc" => "cht",
                _ => suffix,
            };
            break;
        }
        return new(family, language);
    }

    public static IEnumerable<MusicReference> BackgroundMusic(ExCollection game)
    {
        foreach (var row in game.GetSheet<Xiv.BGM>())
        {
            var path = row.File.ToString();
            if (!string.IsNullOrWhiteSpace(path))
                yield return new(path.ToLowerInvariant(), row.RowId, "", false);
        }
    }

    public static IEnumerable<MusicReference> OrchestrionMusic(ExCollection game)
    {
        var titles = game.GetSheet<Xiv.Orchestrion>();
        foreach (var row in game.GetSheet<Xiv.OrchestrionPath>())
        {
            var path = row.File.ToString();
            if (!string.IsNullOrWhiteSpace(path))
                yield return new(
                    path.ToLowerInvariant(),
                    row.RowId,
                    titles.GetOrDefault(row.RowId)?.Name.ToString() ?? "",
                    true
                );
        }
    }

    // Probe only names. No DAT reads are needed to match a numeric clip to an installed index.
    public static Dictionary<uint, string> NumberedVoices(
        string directory,
        Dictionary<uint, uint?> missing,
        CancellationToken token
    )
    {
        var result = new Dictionary<uint, string>();
        bool lines = directory.StartsWith("sound/voice/vo_line", StringComparison.Ordinal);
        if (!lines && !directory.StartsWith("sound/voice/vo_emote", StringComparison.Ordinal))
            return result;
        var endings = lines
            ? new[]
            {
                "_ja.scd",
                "_en.scd",
                "_de.scd",
                "_fr.scd",
                "_chs.scd",
                "_cht.scd",
                "_ko.scd",
                ".scd",
            }
            : new[] { ".scd" };
        foreach (var ending in endings)
        {
            const int digits = 7;
            var bytes = Encoding.ASCII.GetBytes("0000000" + ending);
            // Standard voice clips occupy the 7xxxxxx and 8xxxxxx series.
            for (int number = 7000000; number < 9000000; number++)
            {
                if ((number & 4095) == 0)
                {
                    token.ThrowIfCancellationRequested();
                    if (result.Count == missing.Count)
                        return result;
                }
                number.TryFormat(
                    bytes.AsSpan(0, digits),
                    out _,
                    provider: CultureInfo.InvariantCulture
                );
                uint key = Hash.Compute(Hash.CrcInitialSeed, bytes, 0, bytes.Length);
                if (!missing.TryGetValue(key, out var full))
                    continue;
                string path = directory + "/" + Encoding.ASCII.GetString(bytes);
                if (full == null || full.Value == Hash.Compute(path))
                    result.TryAdd(key, path);
            }
        }
        return result;
    }
}
