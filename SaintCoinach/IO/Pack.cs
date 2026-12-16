using System;
using System.Collections.Generic;
using System.IO;
using Microsoft.Win32.SafeHandles;

namespace SaintCoinach.IO {
    using IOFile = System.IO.File;

    /// <summary>
    ///     Class for a SqPack.
    /// </summary>
    public partial class Pack : IEnumerable<File>, IDisposable {
        #region Static

        private const string IndexFileFormat = "{0:x2}{1:x2}{2:x2}.win32.index";
        private const string Index2FileFormat = "{0:x2}{1:x2}{2:x2}.win32.index2";
        private const string DatFileFormat = "{0:x2}{1:x2}{2:x2}.win32.dat{3}";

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
        public bool KeepInMemory {
            get { lock (_gate) return _keepInMemory; }
            set {
                lock (_gate) {
                    ObjectDisposedException.ThrowIf(_disposed, this);
                    _keepInMemory = value;
                    if (!value) _buffers.Clear();
                }
            }
        }

        #endregion

        #region Helpers

        public Stream GetDataStream(byte datFile = 0) {
            lock (_gate) {
                ObjectDisposedException.ThrowIf(_disposed, this);
                if (datFile > 7) throw new ArgumentOutOfRangeException(nameof(datFile));
                if (_keepInMemory) {
                    if (!_buffers.TryGetValue(datFile, out var bytes)) {
                        bytes = IOFile.ReadAllBytes(GetDatPath(datFile));
                        _buffers.Add(datFile, bytes);
                    }
                    return new MemoryStream(bytes, writable: false);
                }
                if (!_handles.TryGetValue(datFile, out var source)) {
                    var handle = IOFile.OpenHandle(GetDatPath(datFile), options: FileOptions.RandomAccess);
                    try {
                        source = (handle, RandomAccess.GetLength(handle));
                        _handles.Add(datFile, source);
                    } catch {
                        handle.Dispose();
                        throw;
                    }
                }
                return new DatStream(source.Handle, source.Length);
            }
        }

        private string GetDatPath(byte datFile) =>
            Path.Combine(DataDirectory.FullName, Id.Expansion,
                string.Format(DatFileFormat, Id.TypeKey, Id.ExpansionKey, Id.Number, datFile));

        public void Dispose() {
            lock (_gate) {
                if (_disposed) return;
                _disposed = true;
                foreach (var source in _handles.Values) source.Handle.Dispose();
                _handles.Clear();
                _buffers.Clear();
            }
        }

        #endregion

        public override string ToString() {
            return string.Format("{0}/{1:x2}{2:x2}{3:x2}", Id.Expansion, Id.TypeKey, Id.ExpansionKey, Id.Number);
        }


        #region Constructor

        public Pack(string dataPath, PackIdentifier id) : this(null, new DirectoryInfo(dataPath), id) { }
        public Pack(DirectoryInfo dataDirectory, PackIdentifier id) : this(null, dataDirectory, id) { }

        public Pack(PackCollection collection, string dataPath, PackIdentifier id)
            : this(collection, new DirectoryInfo(dataPath), id) { }

        public Pack(PackCollection collection, DirectoryInfo dataDirectory, PackIdentifier id) {
            if (dataDirectory == null)
                throw new ArgumentNullException("dataDirectory");
            if (!dataDirectory.Exists)
                throw new DirectoryNotFoundException();

            Collection = collection;
            DataDirectory = dataDirectory;
            this.Id = id;

            var indexPath = Path.Combine(DataDirectory.FullName, id.Expansion, string.Format(IndexFileFormat, Id.TypeKey, Id.ExpansionKey, Id.Number));
            var index2Path = Path.Combine(DataDirectory.FullName, id.Expansion, string.Format(Index2FileFormat, Id.TypeKey, Id.ExpansionKey, Id.Number));
            if (IOFile.Exists(indexPath))
                Source = new IndexSource(this, new Index(id, indexPath));
            else if (IOFile.Exists(index2Path))
                Source = new Index2Source(this, new Index2(id, index2Path));
            else
                throw new FileNotFoundException();
        }

        #endregion

        #region Fields

        public bool FileExists(string path) {
            return Source.FileExists(path);
        }
        public bool TryGetFile(string path, out File value) {
            return Source.TryGetFile(path, out value);
        }
        public File GetFile(string path) {
            return Source.GetFile(path);
        }

        #endregion

        #region IEnumerable<File> Members

        public IEnumerator<File> GetEnumerator() {
            return Source.GetEnumerator();
        }

        #endregion

        #region IEnumerable Members

        System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() {
            return GetEnumerator();
        }

        #endregion
    }
}
