using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using Microsoft.Win32.SafeHandles;

namespace SaintCoinach.IO
{
    using IOFile = System.IO.File;

    /// <summary>
    ///     Class for a SqPack.
    /// </summary>
    public partial class Pack : IEnumerable<File>, IDisposable
    {
        #region Static

        private const string IndexFileFormat = "{0:x2}{1:x2}{2:x2}.win32{3}.index";
        private const string Index2FileFormat = "{0:x2}{1:x2}{2:x2}.win32{3}.index2";
        private const string DatFileFormat = "{0:x2}{1:x2}{2:x2}.win32{4}.dat{3}";

        #endregion

        #region Fields

        private readonly object _gate = new();
        private readonly Dictionary<byte, (SafeFileHandle Handle, long Length)> _handles = new();
        private readonly Dictionary<byte, byte[]> _buffers = new();
        private bool _keepInMemory;
        private bool _disposed;

        #endregion

        #region Properties

        public PackIdentifier Id { get; private set; }
        public PackCollection Collection { get; private set; }
        public DirectoryInfo DataDirectory { get; private set; }
        public IPackSource Source { get; private set; }

        // Mode changes affect new cursors only. Existing cursors retain their backing store.
        public bool KeepInMemory
        {
            get
            {
                lock (_gate)
                    return _keepInMemory;
            }
            set
            {
                lock (_gate)
                {
                    ObjectDisposedException.ThrowIf(_disposed, this);
                    _keepInMemory = value;
                    if (!value)
                        _buffers.Clear();
                }
            }
        }

        #endregion

        #region Helpers

        public Stream GetDataStream(byte datFile = 0)
        {
            lock (_gate)
            {
                ObjectDisposedException.ThrowIf(_disposed, this);
                if (datFile > 7)
                    throw new ArgumentOutOfRangeException(nameof(datFile));
                if (_keepInMemory)
                {
                    if (!_buffers.TryGetValue(datFile, out var bytes))
                    {
                        bytes = IOFile.ReadAllBytes(GetDatPath(datFile));
                        _buffers.Add(datFile, bytes);
                    }
                    return new MemoryStream(bytes, writable: false);
                }
                if (!_handles.TryGetValue(datFile, out var source))
                {
                    var handle = IOFile.OpenHandle(
                        GetDatPath(datFile),
                        options: FileOptions.RandomAccess
                    );
                    try
                    {
                        source = (handle, RandomAccess.GetLength(handle));
                        _handles.Add(datFile, source);
                    }
                    catch
                    {
                        handle.Dispose();
                        throw;
                    }
                }
                return new DatStream(source.Handle, source.Length);
            }
        }

        private string GetDatPath(byte datFile) =>
            Path.Combine(
                archiveDirectory,
                string.Format(
                    DatFileFormat,
                    Id.TypeKey,
                    Id.ExpansionKey,
                    Id.Number,
                    datFile,
                    _variant
                )
            );

        public void Dispose()
        {
            lock (_gate)
            {
                if (_disposed)
                    return;
                _disposed = true;
                foreach (var source in _handles.Values)
                    source.Handle.Dispose();
                _handles.Clear();
                _buffers.Clear();
            }
        }

        #endregion

        public override string ToString()
        {
            return string.Format(
                "{0}/{1:x2}{2:x2}{3:x2}",
                Id.Expansion,
                Id.TypeKey,
                Id.ExpansionKey,
                Id.Number
            );
        }

        #region Constructor

        public Pack(string dataPath, PackIdentifier id)
            : this(null, new DirectoryInfo(dataPath), id) { }

        public Pack(DirectoryInfo dataDirectory, PackIdentifier id)
            : this(null, dataDirectory, id) { }

        public Pack(PackCollection collection, string dataPath, PackIdentifier id)
            : this(collection, new DirectoryInfo(dataPath), id) { }

        public Pack(PackCollection collection, DirectoryInfo dataDirectory, PackIdentifier id)
            : this(collection, dataDirectory, id, false) { }

        private readonly string _variant;
        private readonly string archiveDirectory;

        private static string ArchiveDirectory(DirectoryInfo root, PackIdentifier id) =>
            id.ExpansionKey == 0 && PackCollection.HasLooseTables(root.FullName)
                ? root.FullName
                : Path.Combine(root.FullName, id.Expansion);

        internal Pack(
            PackCollection collection,
            DirectoryInfo dataDirectory,
            PackIdentifier id,
            bool dVariant
        )
        {
            _variant = dVariant ? ".d" : "";
            if (dataDirectory == null)
                throw new ArgumentNullException("dataDirectory");
            if (!dataDirectory.Exists)
                throw new DirectoryNotFoundException();

            Collection = collection;
            DataDirectory = dataDirectory;
            this.Id = id;
            archiveDirectory = ArchiveDirectory(dataDirectory, id);

            var indexPath = Path.Combine(
                archiveDirectory,
                string.Format(IndexFileFormat, Id.TypeKey, Id.ExpansionKey, Id.Number, _variant)
            );
            var index2Path = Path.Combine(
                archiveDirectory,
                string.Format(Index2FileFormat, Id.TypeKey, Id.ExpansionKey, Id.Number, _variant)
            );
            if (IOFile.Exists(indexPath))
                Source = new IndexSource(this, new Index(id, indexPath));
            else if (IOFile.Exists(index2Path))
                Source = new Index2Source(this, new Index2(id, index2Path));
            else
                throw new FileNotFoundException();
        }

        #endregion

        #region Fields

        public bool DVariant => _variant.Length != 0;

        internal static bool IsInstalled(DirectoryInfo root, PackIdentifier id, bool variant)
        {
            string PathFor(string format) =>
                Path.Combine(
                    ArchiveDirectory(root, id),
                    string.Format(
                        format,
                        id.TypeKey,
                        id.ExpansionKey,
                        id.Number,
                        variant ? ".d" : ""
                    )
                );
            return IOFile.Exists(PathFor(IndexFileFormat))
                || IOFile.Exists(PathFor(Index2FileFormat));
        }

        public File OpenEntry(uint? folder, uint key) =>
            Source switch
            {
                IndexSource index when folder.HasValue => index.GetFile(folder.Value, key),
                Index2Source full when !folder.HasValue => full.GetFile(key),
                _ => throw new InvalidDataException("Archive key does not match the index type."),
            };

        public IEnumerable<(uint? Folder, uint Key, long Offset, byte Dat)> Entries(
            CancellationToken token
        )
        {
            if (Source is IndexSource index)
            {
                foreach (var (folder, directory) in index.Index.Directories)
                foreach (var (key, file) in directory.Files)
                {
                    token.ThrowIfCancellationRequested();
                    if (!file.IsCollision)
                        yield return (folder, key, file.Offset, file.DatFile);
                }
            }
            else if (Source is Index2Source full)
            {
                foreach (var (key, file) in full.Index.Files)
                {
                    token.ThrowIfCancellationRequested();
                    if (!file.IsCollision)
                        yield return (null, key, file.Offset, file.DatFile);
                }
            }
        }

        public bool UsesFullHashes => Source is Index2Source;

        public static ulong Identity(uint? folder, uint key) =>
            folder is uint dir ? ((ulong)dir << 32) | key : key;

        // Keep the secondary index local to its pack, including the .d variant.
        private Index2 _fullIndex;
        private bool _readFullIndex;

        public bool TryConfirmPath(string path, out IIndexFile entry, out string proof)
        {
            entry = null;
            proof = null;
            int split = path.LastIndexOf('/');
            if (split <= 0 || !PackIdentifier.TryGet(path, out var id) || !Id.Equals(id))
                return false;
            IndexFile primary = null;
            if (
                Source is IndexSource index
                && (
                    !index.Index.Directories.TryGetValue(Hash.Compute(path[..split]), out var dir)
                    || !dir.Files.TryGetValue(Hash.Compute(path[(split + 1)..]), out primary)
                    || primary.IsCollision
                )
            )
                return false;
            Index2 full;
            lock (_gate)
            {
                if (!_readFullIndex)
                {
                    _fullIndex = ReadFullIndex();
                    _readFullIndex = true;
                }
                full = _fullIndex;
            }
            if (full != null)
            {
                if (
                    !full.Files.TryGetValue(Hash.Compute(path), out var hit)
                    || hit.IsCollision
                    || primary != null
                        && (hit.DatFile != primary.DatFile || hit.Offset != primary.Offset)
                )
                    return false;
                entry = (IIndexFile)primary ?? hit;
                proof = primary == null ? "index2" : "both";
                return true;
            }
            if (primary == null)
                return false;
            entry = primary;
            proof = "index";
            return true;
        }

        public string VerifyPath(string path, uint? folder, uint key, byte dat, long offset)
        {
            if (
                !TryConfirmPath(path, out var entry, out var proof)
                || folder != (entry as IndexFile)?.DirectoryKey
                || key != entry.FileKey
                || dat != entry.DatFile
                || offset != entry.Offset
            )
                throw new InvalidDataException(
                    "The archive indexes do not confirm the selected file."
                );
            return proof;
        }

        public Index2 ReadFullIndex()
        {
            if (Source is Index2Source source)
                return source.Index;
            var path = Path.Combine(
                archiveDirectory,
                string.Format(Index2FileFormat, Id.TypeKey, Id.ExpansionKey, Id.Number, _variant)
            );
            return IOFile.Exists(path) ? new Index2(Id, path) : null;
        }

        public bool FileExists(string path)
        {
            if (!Source.FileExists(path))
                return false;
            Collection.Observe(path);
            return true;
        }

        public bool TryGetFile(string path, out File value)
        {
            if (!Source.TryGetFile(path, out value))
                return false;
            Collection.Observe(path);
            return true;
        }

        public File GetFile(string path)
        {
            var file = Source.GetFile(path);
            if (file != null)
                Collection.Observe(path);
            return file;
        }

        #endregion

        #region IEnumerable<File> Members

        public IEnumerator<File> GetEnumerator()
        {
            return Source.GetEnumerator();
        }

        #endregion

        #region IEnumerable Members

        System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator()
        {
            return GetEnumerator();
        }

        #endregion
    }
}
