using System;
using System.Linq;
using System.Collections.Generic;
using System.IO;

namespace SaintCoinach.IO {
    public class PackCollection : IDisposable {
        #region Fields

        private readonly Dictionary<PackIdentifier, Pack> _Packs = new();
        private bool _disposed;

        #endregion

        #region Properties

        public DirectoryInfo DataDirectory { get; private set; }

        public IEnumerable<Pack> Packs { get { lock (_Packs) return _Packs.Values.ToArray(); } }

        #endregion

        #region Constructor

        public PackCollection(string dataDirectory) : this(new DirectoryInfo(dataDirectory)) { }

        public PackCollection(DirectoryInfo dataDirectory) {
            if (dataDirectory == null)
                throw new ArgumentNullException("dataDirectory");
            if (!dataDirectory.Exists)
                throw new DirectoryNotFoundException();

            DataDirectory = dataDirectory;
        }

        #endregion

        #region Get

        public bool FileExists(string path) {
            return TryGetPack(path, out var pack) && pack.FileExists(path);
        }

        public File GetFile(string path) {
            var pack = GetPack(path);
            return pack.GetFile(path);
        }

        public Pack GetPack(PackIdentifier id) {
            lock (_Packs) {
                ObjectDisposedException.ThrowIf(_disposed, this);
                if (!_Packs.TryGetValue(id, out var pack)) {
                    pack = new Pack(this, DataDirectory, id);
                    _Packs.Add(id, pack);
                }
                return pack;
            }
        }

        public void Dispose() {
            lock (_Packs) {
                if (_disposed) return;
                _disposed = true;
                foreach (var pack in _Packs.Values) pack.Dispose();
                _Packs.Clear();
            }
        }

        public Pack GetPack(string path) {
            var id = PackIdentifier.Get(path);
            return GetPack(id);
        }

        public bool TryGetFile(string path, out File file) {
            if (TryGetPack(path, out var pack))
                return pack.TryGetFile(path, out file);

            file = null;
            return false;
        }

        bool PACK_FILE_NOT_FOUND_ERROR_REPORTED = false;

        public bool TryGetPack(string path, out Pack pack) {
            pack = null;

            if (!PackIdentifier.TryGet(path, out var id))
                return false;

            try {
                pack = GetPack(id);
            } catch (FileNotFoundException notFound) {
                if (!PACK_FILE_NOT_FOUND_ERROR_REPORTED) {
                    System.Diagnostics.Debug.WriteLine($"Path {path} requested pack {id.Expansion}/{id.Type}-{id.Number} should exist, but not found actually. Maybe we are handling incomplete game installation. This error will be muted.");
                    System.Diagnostics.Debug.WriteLine(notFound.Message);
                    Console.WriteLine($"Path {path} requested pack {id.Expansion}/{id.Type}-{id.Number} should exist, but not found actually. Maybe we are handling incomplete game installation. This error will be muted.");
                    Console.WriteLine(notFound.Message);
                    PACK_FILE_NOT_FOUND_ERROR_REPORTED = true;
                }
                
                return false;
            }
            return true;
        }

        #endregion
    }
}
