using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;

namespace SaintCoinach.IO
{
    public class PackCollection : IDisposable
    {
        #region Fields

        private readonly Dictionary<(PackIdentifier Id, bool DVariant), Pack> _Packs = new();
        private bool _disposed;

        #endregion

        #region Properties

        public DirectoryInfo DataDirectory { get; private set; }

        public IEnumerable<Pack> Packs
        {
            get
            {
                lock (_Packs)
                    return _Packs.Values.ToArray();
            }
        }

        #endregion

        #region Constructor

        public PackCollection(string dataDirectory)
            : this(new DirectoryInfo(dataDirectory)) { }

        public PackCollection(DirectoryInfo dataDirectory)
        {
            if (dataDirectory == null)
                throw new ArgumentNullException("dataDirectory");
            if (!dataDirectory.Exists)
                throw new DirectoryNotFoundException();

            DataDirectory = dataDirectory;
        }

        #endregion

        public static string ResolveDataDirectory(string client)
        {
            var root = Path.GetFullPath(client);
            foreach (
                var folder in new[]
                {
                    Path.Combine(root, "game", "sqpack"),
                    Path.Combine(root, "sqpack"),
                    root,
                }
            )
            {
                if (
                    System.IO.Directory.Exists(Path.Combine(folder, "ffxiv"))
                    || HasLooseTables(folder)
                )
                    return folder;
            }
            throw new DirectoryNotFoundException(
                $"No sqpack or loose 0a table index under {root}."
            );
        }

        internal static bool HasLooseTables(string folder) =>
            System.IO.File.Exists(Path.Combine(folder, "0a0000.win32.index"))
            || System.IO.File.Exists(Path.Combine(folder, "0a0000.win32.index2"));

        public IEnumerable<FileInfo> IndexFiles() =>
            DataDirectory
                .EnumerateFiles(
                    "*.win32.*",
                    HasLooseTables(DataDirectory.FullName)
                        ? SearchOption.TopDirectoryOnly
                        : SearchOption.AllDirectories
                )
                .Where(f => f.Extension is ".index" or ".index2");

        public IEnumerable<(PackIdentifier Identifier, bool DVariant)> InstalledPacks()
        {
            var seen = new HashSet<(PackIdentifier, bool)>();
            foreach (
                var f in IndexFiles()
                    .OrderBy(f => f.Name.Split('.')[0], StringComparer.Ordinal)
                    .ThenBy(f => f.Name.Contains(".d.", StringComparison.Ordinal))
            )
            {
                var parts = f.Name.Split('.');
                if (
                    parts.Length is not (3 or 4)
                    || parts[0].Length != 6
                    || parts[1] != "win32"
                    || parts.Length == 4 && parts[2] != "d"
                    || !int.TryParse(
                        parts[0],
                        System.Globalization.NumberStyles.HexNumber,
                        null,
                        out int id
                    )
                )
                    continue;
                if (
                    !PackIdentifier.KeyToTypeMap.ContainsKey((byte)(id >> 16))
                    || !PackIdentifier.KeyToExpansionMap.ContainsKey((byte)(id >> 8))
                )
                    continue;
                var key = new PackIdentifier((byte)(id >> 16), (byte)(id >> 8), (byte)id);
                if (seen.Add((key, parts.Length == 4)))
                    yield return (key, parts.Length == 4);
            }
        }

        // Resolve paths in the base pack first. Explicit pack requests always retain their variant.
        private readonly Dictionary<PackIdentifier, Pack[]> _installed = new();

        public IReadOnlyList<Pack> InstalledVariants(PackIdentifier id)
        {
            lock (_Packs)
            {
                ObjectDisposedException.ThrowIf(_disposed, this);
                if (_installed.TryGetValue(id, out var found))
                    return found;
                var variants = new List<Pack>(2);
                foreach (bool variant in new[] { false, true })
                    if (Pack.IsInstalled(DataDirectory, id, variant))
                        variants.Add(GetPack(id, variant));
                return _installed[id] = variants.ToArray();
            }
        }

        // Opt-in, per client. Observations are hints only and must be checked against both indexes.
        private HashSet<string> _observed;
        private readonly object _observationLock = new();

        public void EnablePathDiscovery()
        {
            lock (_observationLock)
                _observed ??= new(StringComparer.OrdinalIgnoreCase);
        }

        internal void Observe(string path)
        {
            if (Volatile.Read(ref _observed) == null || path is not { Length: > 2 and <= 512 })
                return;
            lock (_observationLock)
            {
                if (_observed.Count < 65536 && path.IndexOfAny(['\r', '\n', '\0']) < 0)
                    _observed.Add(path);
            }
        }

        public string[] DrainObservedPaths()
        {
            lock (_observationLock)
            {
                if (_observed == null)
                    return Array.Empty<string>();
                var paths = _observed.ToArray();
                _observed.Clear();
                return paths;
            }
        }

        #region Get

        public bool FileExists(string path)
        {
            return TryGetPack(path, out var pack) && pack.FileExists(path);
        }

        public File GetFile(string path)
        {
            var pack = GetPack(path);
            return pack.GetFile(path);
        }

        public Pack GetPack(PackIdentifier id) => GetPack(id, false);

        public Pack GetPack(PackIdentifier id, bool dVariant)
        {
            lock (_Packs)
            {
                ObjectDisposedException.ThrowIf(_disposed, this);
                if (!_Packs.TryGetValue((id, dVariant), out var pack))
                {
                    pack = new Pack(this, DataDirectory, id, dVariant);
                    _Packs.Add((id, dVariant), pack);
                }
                return pack;
            }
        }

        public void Dispose()
        {
            lock (_Packs)
            {
                if (_disposed)
                    return;
                _disposed = true;
                foreach (var pack in _Packs.Values)
                    pack.Dispose();
                _Packs.Clear();
                _installed.Clear();
            }
        }

        public Pack GetPack(string path)
        {
            if (TryGetPack(path, out var pack))
                return pack;
            return GetPack(PackIdentifier.Get(path));
        }

        public bool TryGetFile(string path, out File file)
        {
            if (TryGetPack(path, out var pack))
                return pack.TryGetFile(path, out file);

            file = null;
            return false;
        }

        public bool TryGetPack(string path, out Pack pack)
        {
            pack = null;
            if (!PackIdentifier.TryGet(path, out var id))
                return false;
            var packs = InstalledVariants(id);
            if (packs.Count == 0)
                return false;
            pack =
                packs.Count > 1 && !packs[0].FileExists(path) && packs[1].FileExists(path)
                    ? packs[1]
                    : packs[0];
            return true;
        }

        #endregion
    }
}
