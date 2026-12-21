using System.Diagnostics;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using SaintCoinach.Schema.Formats.V2;
using SaintCoinach.Schema.Layout;
using SaintCoinach.Schema.Model;

namespace SaintCoinach.Definitions;

public sealed record ReleaseOptions(
    string Repository,
    string? Pin = null,
    bool Offline = false,
    string? CacheRoot = null
);

public sealed record ReleasedSheet(
    string Commit,
    string Branch,
    SheetDefinition Definition,
    SheetLayout Snapshot
);

public static class ClientSignature
{
    // v1: ordinal sheet names and little-endian physical EXH data. No paths, languages or game.ver.
    public static string Compute(IEnumerable<SheetLayout> layouts)
    {
        using var buffer = new MemoryStream();
        using var writer = new BinaryWriter(buffer, Encoding.UTF8, true);
        writer.Write("SC.EXH.1");
        foreach (var layout in layouts.OrderBy(l => l.Name, StringComparer.Ordinal))
        {
            writer.Write(layout.Name);
            writer.Write(layout.IsSubrow);
            writer.Write((int?)layout.FixedRowSize ?? -1);
            writer.Write(layout.Columns.Count);
            foreach (var column in layout.Columns)
            {
                writer.Write((ushort)column.Type);
                writer.Write(column.Offset);
            }
        }
        return Convert.ToHexStringLower(
            SHA256.HashData(buffer.GetBuffer().AsSpan(0, (int)buffer.Length))
        );
    }
}

/// <summary>A fetch changes only a private bare cache. All reads use immutable commit IDs.</summary>
public sealed class DefinitionReleases
{
    private const string Prefix = "refs/sc/release/";
    private readonly string cache;
    private readonly List<(string Signature, string Commit)> releases = [];
    private readonly List<ReleaseIndex> indexes = [];
    private readonly HashSet<string> warnings = new(StringComparer.Ordinal);
    public IReadOnlyCollection<string> Warnings => warnings;

    private sealed record ReleaseIndex(
        string Branch,
        string Commit,
        HashSet<string> Files,
        Dictionary<string, long> Changed
    );

    public string Status { get; }
    public bool Pinned { get; }

    public DefinitionReleases(ReleaseOptions options)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(options.Repository);
        var remote = options.Repository;
        if (
            !remote.StartsWith("https://", StringComparison.OrdinalIgnoreCase)
            && !remote.StartsWith("ssh://", StringComparison.OrdinalIgnoreCase)
            && !Regex.IsMatch(remote, @"^git@[\w.-]+:")
        )
            remote = Path.GetFullPath(remote);
        var key = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(remote)));
        cache = Path.Combine(
            options.CacheRoot
                ?? Environment.GetEnvironmentVariable("SAINTCOINACH_RELEASE_CACHE")
                ?? Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "SaintCoinach",
                    "releases"
                ),
            key
        );
        Pinned = options.Pin != null;
        Directory.CreateDirectory(cache);
        if (!File.Exists(Path.Combine(cache, "HEAD")))
            Git(cache, "init", "--bare", "--quiet");
        var status = "offline";
        if (!options.Offline)
        {
            try
            {
                void Fetch(string url) =>
                    Git(
                        cache,
                        "fetch",
                        "--quiet",
                        "--atomic",
                        "--prune",
                        "--no-tags",
                        "--no-write-fetch-head",
                        "--no-recurse-submodules",
                        "--",
                        url,
                        $"+refs/heads/release/*:{Prefix}*"
                    );
                try
                {
                    Fetch(remote);
                }
                catch (IOException) when (Directory.Exists(remote))
                {
                    // Git for Windows may lack a usable shell for the local upload-pack transport.
                    var bundle = Path.Combine(cache, Guid.NewGuid() + ".bundle");
                    try
                    {
                        Git(remote, "bundle", "create", bundle, "--branches=release/*");
                        Fetch(bundle);
                    }
                    finally
                    {
                        File.Delete(bundle);
                    }
                }
                status = "updated";
            }
            catch (Exception ex) when (ex is IOException or TimeoutException)
            {
                status = $"fetch failed, using cache ({ex.Message})";
            }
        }

        var refs = Text(
            cache,
            "for-each-ref",
            "--sort=refname",
            "--sort=-committerdate",
            "--format=%(refname) %(objectname)",
            Prefix
        );
        foreach (
            var line in refs.Split(
                '\n',
                StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries
            )
        )
        {
            var pair = line.Split(' ');
            var signature = pair[0][Prefix.Length..];
            if (Regex.IsMatch(signature, "^[0-9a-f]{64}(-[0-9a-f]{12})?$"))
                releases.Add((signature, pair[1]));
        }
        Status = $"{status}, {releases.Count} release branches";
        if (options.Pin is { } pin)
        {
            var match = releases.FirstOrDefault(r =>
                pin == "release/" + r.Signature || pin == r.Commit
            );
            if (match == default)
                throw new InvalidDataException($"Unknown release pin '{pin}'. {Status}");
            releases.Clear();
            releases.Add(match);
        }
    }

    public XivRules? ResolveRules()
    {
        EnsureIndexes();
        const string file = "Definitions/" + XivRules.RelativePath;
        var archives = new Dictionary<string, ZipArchive>();
        IEnumerable<ReleaseIndex> Candidates(string path) =>
            indexes
                .Where(i => i.Files.Contains(path))
                .OrderByDescending(i => i.Changed.GetValueOrDefault(path));
        string ReadFile(ReleaseIndex index, string path)
        {
            if (!archives.TryGetValue(index.Commit, out var zip))
            {
                zip = new ZipArchive(
                    new MemoryStream(
                        Git(cache, "archive", "--format=zip", index.Commit, "Definitions/config")
                    )
                );
                archives.Add(index.Commit, zip);
            }
            return Read(zip.GetEntry(path) ?? throw new InvalidDataException(path));
        }
        try
        {
            foreach (var index in Candidates(file))
            {
                try
                {
                    return XivRules.ReadSet(
                        ReadFile(index, file),
                        index.Commit,
                        name =>
                        {
                            var path = "Definitions/config/" + name;
                            foreach (var candidate in Candidates(path))
                            {
                                try
                                {
                                    var text = ReadFile(candidate, path);
                                    XivRules.Parse(text, candidate.Commit);
                                    return (text, candidate.Commit);
                                }
                                catch (Exception ex) when (!Pinned && InvalidMapping(ex))
                                {
                                    warnings.Add(
                                        $"{candidate.Commit}: skipped {path}: {ex.Message}"
                                    );
                                }
                            }
                            throw new InvalidDataException($"Missing mapping {path}.");
                        },
                        tolerateErrors: !Pinned
                    );
                }
                catch (Exception ex) when (!Pinned && InvalidMapping(ex))
                {
                    warnings.Add($"{index.Commit}: skipped {file}: {ex.Message}");
                }
            }
        }
        finally
        {
            foreach (var archive in archives.Values)
                archive.Dispose();
        }
        static bool InvalidMapping(Exception ex) =>
            ex
                is InvalidDataException
                    or System.Text.Json.JsonException
                    or InvalidOperationException
                    or ArgumentException
                    or OverflowException
                    or FormatException;
        return Pinned ? XivRules.Missing(releases[0].Commit) : null;
    }

    private void EnsureIndexes()
    {
        // Branch names identify publication batches only. Rank each file independently so
        // an unrelated edit on an older branch cannot undo a newer field identification.
        if (indexes.Count == 0)
        {
            foreach (var (id, commit) in releases.DistinctBy(r => r.Commit))
            {
                var files = Text(cache, "ls-tree", "-r", "--name-only", commit, "--", "Definitions")
                    .Split(
                        '\n',
                        StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries
                    )
                    .ToHashSet(StringComparer.Ordinal);
                var changed = new Dictionary<string, long>(StringComparer.Ordinal);
                if (releases.Count > 1)
                {
                    var history = Text(
                        cache,
                        "log",
                        "--first-parent",
                        "--format=@%ct",
                        "--name-only",
                        "--no-renames",
                        commit,
                        "--",
                        ":(glob)Definitions/*.json",
                        ":(glob)Definitions/config/*.json"
                    );
                    long time = 0;
                    foreach (
                        var line in history.Split(
                            '\n',
                            StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries
                        )
                    )
                    {
                        if (line[0] == '@')
                            time = long.Parse(
                                line.AsSpan(1),
                                System.Globalization.CultureInfo.InvariantCulture
                            );
                        else
                            changed.TryAdd(line, time);
                    }
                }
                indexes.Add(new("release/" + id, commit, files, changed));
            }
        }
    }

    public Dictionary<string, ReleasedSheet> Resolve(
        IReadOnlyDictionary<string, SheetLayout> layouts
    )
    {
        EnsureIndexes();
        var result = new Dictionary<string, ReleasedSheet>(StringComparer.Ordinal);
        var open = new Dictionary<string, ZipArchive>();
        try
        {
            foreach (var (name, actual) in layouts)
            {
                var file = $"Definitions/{name}.json";
                var snapshot = "Definitions/layouts/" + LayoutSnapshot.FileName(actual);
                foreach (
                    var index in indexes
                        .Where(i => i.Files.Contains(snapshot) && i.Files.Contains(file))
                        .OrderByDescending(i => i.Changed.GetValueOrDefault(file))
                )
                {
                    if (!open.TryGetValue(index.Commit, out var zip))
                    {
                        zip = OpenArchive(cache, index.Commit);
                        open.Add(index.Commit, zip);
                    }
                    try
                    {
                        var sheet = Verify(zip, index.Commit, index.Branch, actual);
                        result.Add(name, sheet);
                        break;
                    }
                    catch (Exception ex)
                        when (!Pinned
                            && ex
                                is InvalidDataException
                                    or System.Text.Json.JsonException
                                    or InvalidOperationException
                                    or ArgumentException
                                    or OverflowException
                                    or FormatException
                        )
                    {
                        warnings.Add($"{index.Commit}: skipped {name}: {ex.Message}");
                    }
                }
            }
            return result;
        }
        finally
        {
            foreach (var archive in open.Values)
                archive.Dispose();
        }
    }

    private static ZipArchive OpenArchive(string repository, string commit) =>
        new(new MemoryStream(Git(repository, "archive", "--format=zip", commit, "Definitions")));

    private static ReleasedSheet Verify(
        ZipArchive zip,
        string commit,
        string branch,
        SheetLayout actual
    )
    {
        var name = actual.Name;
        var file = zip.GetEntry($"Definitions/{name}.json");
        var snapshot = zip.GetEntry("Definitions/layouts/" + LayoutSnapshot.FileName(actual));
        if (file == null || snapshot == null)
            throw new InvalidDataException($"{name}: missing definition or snapshot in {commit}.");
        var baseline = LayoutSnapshot.Parse(Read(snapshot));
        if (baseline.Name != name || LayoutComparison.Compare(baseline, actual) != null)
            throw new InvalidDataException($"{name}: incompatible EXH snapshot.");
        var def = DefinitionJson.Parse(Read(file));
        if (
            def.Sheet != name
            || def.Versions.Sum(v => v.Fingerprints.Count(f => f == actual.Fingerprint)) != 1
        )
            throw new InvalidDataException($"{name}: missing or ambiguous definition.");
        var check = DefinitionCheck.Evaluate(actual, def, null);
        if (!check.Compatible)
            throw new InvalidDataException($"{name}: {check.Issues.First().Message}");
        return new(commit, branch, def, baseline);
    }

    private static string Read(ZipArchiveEntry entry)
    {
        if (entry.Length > 16 * 1024 * 1024)
            throw new InvalidDataException($"Oversized entry: {entry.FullName}");
        using var reader = new StreamReader(entry.Open());
        return reader.ReadToEnd();
    }

    // Publish only the validated commit, never unstaged edits. Never move an existing branch or push.
    public static string Prepare(
        string repository,
        IReadOnlyDictionary<string, SheetLayout> layouts,
        bool create
    )
    {
        if (layouts.Count == 0)
            throw new InvalidDataException("Empty client layout.");
        var commit = Text(repository, "rev-parse", "--verify", "HEAD^{commit}");
        var branch = $"release/{ClientSignature.Compute(layouts.Values)}-{commit[..12]}";
        using var zip = OpenArchive(repository, commit);
        if (zip.GetEntry("Definitions/" + XivRules.RelativePath) is { } config)
            XivRules.ReadSet(
                Read(config),
                commit,
                name =>
                    (
                        Read(
                            zip.GetEntry("Definitions/config/" + name)
                                ?? throw new InvalidDataException($"Missing {name}.")
                        ),
                        commit
                    )
            );
        else if (
            zip.Entries.Any(e =>
                e.FullName.StartsWith("Definitions/config/") && e.Name.EndsWith(".json")
            )
        )
            throw new InvalidDataException("Missing config/xiv.json manifest.");
        foreach (var actual in layouts.Values)
            Verify(zip, commit, branch, actual);
        if (create)
            Git(repository, "branch", "--no-track", branch, commit);
        return $"{branch} {commit} ({layouts.Count} sheets)";
    }

    private static string Text(string directory, params string[] args) =>
        Encoding.UTF8.GetString(Git(directory, args)).Trim();

    private static byte[] Git(string directory, params string[] args)
    {
        var info = new ProcessStartInfo("git")
        {
            WorkingDirectory = directory,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            RedirectStandardInput = true,
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        foreach (
            var name in new[]
            {
                "GIT_DIR",
                "GIT_WORK_TREE",
                "GIT_INDEX_FILE",
                "GIT_COMMON_DIR",
                "GIT_OBJECT_DIRECTORY",
            }
        )
            info.Environment.Remove(name);
        info.Environment["GIT_TERMINAL_PROMPT"] = "0";
        info.Environment["GCM_INTERACTIVE"] = "Never";
        info.Environment["GIT_ALLOW_PROTOCOL"] = "https:ssh:file";
        foreach (var arg in args)
            info.ArgumentList.Add(arg);
        using var process = Process.Start(info) ?? throw new IOException("Cannot start Git.");
        process.StandardInput.Close();
        using var output = new MemoryStream();
        var copy = process.StandardOutput.BaseStream.CopyToAsync(output);
        var errors = process.StandardError.ReadToEndAsync();
        if (!process.WaitForExit(30000))
        {
            process.Kill(true);
            throw new TimeoutException($"git {args[0]} timed out.");
        }
        copy.GetAwaiter().GetResult();
        var error = errors.GetAwaiter().GetResult();
        if (process.ExitCode != 0)
            throw new IOException(
                $"git {args[0]} failed: {Regex.Replace(error.Trim(), @"://[^/\s]+@", "://***@")}"
            );
        return output.ToArray();
    }
}
