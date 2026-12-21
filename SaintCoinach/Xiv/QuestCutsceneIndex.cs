#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using SaintCoinach.Ex;

namespace SaintCoinach.Xiv;

public sealed record QuestMusic(int QuestId, int MusicId, string Instruction, string Path);

public sealed record QuestCutscene(
    int QuestId,
    string QuestName,
    int CutsceneId,
    string Path,
    bool Replayable
);

/// <summary>Local references only. A CUTB can be shared by several quests and several Cutscene rows.</summary>
public sealed class QuestCutsceneIndex
{
    #region Fields
    const int QuestRowBase = 65536;
    #endregion
    #region Properties
    public ILookup<int, QuestCutscene> ByQuest { get; }
    public ILookup<string, QuestCutscene> ByPath { get; }
    public int SkippedRows { get; }
    #endregion

    private QuestCutsceneIndex(List<QuestCutscene> links, int skipped)
    {
        ByQuest = links.ToLookup(link => link.QuestId);
        ByPath = links.ToLookup(link => link.Path, StringComparer.OrdinalIgnoreCase);
        SkippedRows = skipped;
    }

    // LCUT_ACTION, LCUT_MOTION and LCUT_ACTOR use different id namespaces.
    public static bool IsCutsceneParameter(string name) =>
        !name.Contains("BGM", StringComparison.Ordinal)
        && (
            name.StartsWith("CUTSCENE", StringComparison.Ordinal)
            || name.StartsWith("CUT_SCENE", StringComparison.Ordinal)
            || name.StartsWith("CUT_EVENT", StringComparison.Ordinal)
            || name.StartsWith("NCUT_", StringComparison.Ordinal)
        );

    // Quest-wide suggestions only. Nothing in a CUTB identifies which of these tracks was played.
    public IEnumerable<QuestMusic> MusicFor(ExCollection data, string path)
    {
        if (!data.CanReadSheet<BGM>())
            yield break;
        var music = data.GetSheet<BGM>();
        var quests = data.GetSheet<Quest>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var link in ByPath[path].DistinctBy(link => link.QuestId))
        {
            if (!quests.TryGetRow(link.QuestId, out var quest))
                continue;
            foreach (var parameter in quest.QuestParams)
            {
                string key = parameter.ScriptInstruction.ToString();
                if (
                    !key.Contains("BGM", StringComparison.Ordinal)
                    || parameter.ScriptArg is 0 or > int.MaxValue
                    || !music.TryGetRow((int)parameter.ScriptArg, out var row)
                )
                    continue;
                string file = row.File.ToString();
                if (file.Length != 0 && seen.Add(file))
                    yield return new(link.QuestId, row.RowId, key, file);
            }
        }
    }

    public static QuestCutsceneIndex Build(ExCollection data, CancellationToken token)
    {
        var links = new List<QuestCutscene>();
        if (!data.CanReadSheet<Quest>() || !data.CanReadSheet<Cutscene>())
            return new(links, 0);
        int skipped = 0;
        var scenes = data.GetSheet<Cutscene>();
        var journal = new Dictionary<int, List<int>>();
        if (data.CanReadSheet<CompleteJournal>())
            foreach (var entry in data.GetSheet<CompleteJournal>())
            {
                token.ThrowIfCancellationRequested();
                try
                {
                    int questId = checked(QuestRowBase + (int)entry.Unknown0);
                    foreach (int id in entry.CutsceneIds)
                    {
                        if (id <= 0)
                            continue;
                        if (!journal.TryGetValue(questId, out var slots))
                            journal[questId] = slots = [];
                        slots.Add(id);
                    }
                }
                catch (Exception error)
                    when (error is not (OutOfMemoryException or OperationCanceledException))
                {
                    skipped++;
                }
            }

        foreach (var quest in data.GetSheet<Quest>())
        {
            token.ThrowIfCancellationRequested();
            var replay = journal.GetValueOrDefault(quest.RowId);
            var ids = new HashSet<int>();
            try
            {
                foreach (var parameter in quest.QuestParams)
                {
                    uint arg = parameter.ScriptArg;
                    if (
                        arg is > 0 and <= int.MaxValue
                        && IsCutsceneParameter(parameter.ScriptInstruction.ToString())
                    )
                        ids.Add((int)arg);
                }
            }
            catch (Exception error)
                when (error is not (OutOfMemoryException or OperationCanceledException))
            {
                skipped++;
            }
            if (replay != null)
                ids.UnionWith(replay);
            foreach (var id in ids)
            {
                try
                {
                    if (!scenes.TryGetRow(id, out var scene))
                        continue;
                    string stem = scene.Path.ToString().Trim();
                    if (stem.Length == 0)
                        continue;
                    string path = stem.StartsWith("cut/", StringComparison.OrdinalIgnoreCase)
                        ? stem
                        : "cut/" + stem;
                    if (!path.EndsWith(".cutb", StringComparison.OrdinalIgnoreCase))
                        path += ".cutb";
                    links.Add(
                        new(
                            quest.RowId,
                            quest.Name.ToString(),
                            id,
                            path.ToLowerInvariant(),
                            replay?.Contains(id) == true
                        )
                    );
                }
                catch (Exception error)
                    when (error is not (OutOfMemoryException or OperationCanceledException))
                {
                    skipped++;
                }
            }
        }
        return new(links, skipped);
    }
}
