using System;
using System.IO;

namespace SaintCoinach.IO {
    /// <summary>
    ///     A file inside SqPack without special attributes.
    /// </summary>
    public class FileDefault : File {
        #region Fields

        private WeakReference<byte[]> _BufferCache;

        #endregion

        #region Constructors

        public FileDefault(Pack pack, FileCommonHeader header) : base(pack, header) { }

        #endregion

        #region Read

        public override byte[] GetData() {
            byte[] buffer;

            if (_BufferCache != null && _BufferCache.TryGetTarget(out buffer)) return buffer;

            buffer = Read();

            if (_BufferCache == null)
                _BufferCache = new WeakReference<byte[]>(buffer);
            else
                _BufferCache.SetTarget(buffer);

            return buffer;
        }

        private byte[] Read() {
            const int BlockCountOffset = 0x14;
            const int BlockInfoOffset = 0x18;
            const int BlockInfoLength = 0x08;

            using var sourceStream = GetSourceStream();
            var header = CommonHeader._Buffer;
            if (header.Length < BlockInfoOffset)
                throw new InvalidDataException("Missing SqPack block table.");
            var blockCount = BitConverter.ToUInt32(header, BlockCountOffset);
            if (blockCount > (header.Length - BlockInfoOffset) / BlockInfoLength)
                throw new InvalidDataException("Truncated SqPack block table.");

            byte[] data;
            using (var dataStream = new MemoryStream((int)Math.Min(CommonHeader.Length, 1048576L))) {
                for (var i = 0; i < blockCount; ++i) {
                    var blockOffset = BitConverter.ToUInt32(CommonHeader._Buffer, BlockInfoOffset + i * BlockInfoLength);
                    if (blockOffset > sourceStream.Length - CommonHeader.EndOfHeader - 16)
                        throw new InvalidDataException($"Block {i} outside dat file.");
                    sourceStream.Position = CommonHeader.EndOfHeader + blockOffset;
                    ReadBlock(sourceStream, dataStream);
                }

                data = dataStream.ToArray();
            }

            return data;
        }

        #endregion
    }
}
