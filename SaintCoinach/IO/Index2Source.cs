using System;
using System.Collections.Concurrent;
using System.Collections.Generic;

namespace SaintCoinach.IO
{
    public partial class Index2Source : IPackSource
    {
        #region Fields

        private readonly ConcurrentDictionary<uint, WeakReference<File>> _Files =
            new ConcurrentDictionary<uint, WeakReference<File>>();

        private readonly Dictionary<string, uint> _FilePathMap = new Dictionary<string, uint>();

        private readonly Pack _Pack;

        private readonly Index2 _Index;

        #endregion

        #region Properties
        public Index2 Index
        {
            get { return _Index; }
        }
        public Pack Pack
        {
            get { return _Pack; }
        }
        #endregion

        #region Constructor
        internal Index2Source(Pack pack, Index2 index)
        {
            _Pack = pack;
            _Index = index;
        }
        #endregion

        #region IPackSource Members

        public bool FileExists(string path)
        {
            uint hash; /*
            if (!_FilePathMap.TryGetValue(path, out hash))
                _FilePathMap.Add(path, hash = Hash.Compute(path));*/
            hash = Hash.Compute(path);
            return FileExists(hash);
        }

        public bool FileExists(uint hash)
        {
            return Index.Files.ContainsKey(hash);
        }

        public bool TryGetFile(string path, out File value)
        {
            uint hash; /*
            if (!_FilePathMap.TryGetValue(path, out hash))
                _FilePathMap.Add(path, hash = Hash.Compute(path));*/
            hash = Hash.Compute(path);
            var result = TryGetFile(hash, out value);
            if (result)
                value.Path = path;
            return result;
        }

        public bool TryGetFile(uint hash, out File value)
        {
            if (_Files.TryGetValue(hash, out var fileRef) && fileRef.TryGetTarget(out value))
                return true;

            if (Index.Files.TryGetValue(hash, out var index))
            {
                value = FileFactory.Get(this.Pack, index);
                _Files[hash] = new WeakReference<File>(value);
                return true;
            }

            value = null;
            return false;
        }

        public File GetFile(string path)
        {
            uint hash; /*
            if (!_FilePathMap.TryGetValue(path, out hash))
                _FilePathMap.Add(path, hash = Hash.Compute(path));*/
            hash = Hash.Compute(path);
            if (!TryGetFile(hash, out var f))
                throw new System.IO.FileNotFoundException($"Pack file not found '{path}'", path);
            f.Path = path;
            return f;
        }

        public File GetFile(uint hash)
        {
            if (TryGetFile(hash, out var file))
                return file;
            throw new KeyNotFoundException($"Missing index2 file {hash:X8}.");
        }

        #endregion
    }
}
