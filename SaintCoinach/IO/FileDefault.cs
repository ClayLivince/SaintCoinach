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

        // CommonHeader.Length counts allocated archive blocks, not the decoded payload.
        public uint UncompressedLength => BitConverter.ToUInt32(CommonHeader._Buffer, 8);

        // Indexing a PAP only needs its leading clip directory. Avoid inflating the Havok payload.
        public byte[] ReadPrefix(int length) {
            if (length < 0) throw new ArgumentOutOfRangeException(nameof(length));
            if (_BufferCache != null && _BufferCache.TryGetTarget(out var cached))
                return cached.AsSpan(0, Math.Min(length, cached.Length)).ToArray();
            return Read(length);
        }

        // Block entries store the uncompressed size at +6. Skip unrelated blocks for paged viewers.
        public byte[] ReadRange(long offset, int count) {
            if (offset < 0 || offset > UncompressedLength) throw new ArgumentOutOfRangeException(nameof(offset));
            if (count < 0) throw new ArgumentOutOfRangeException(nameof(count));
            var length = (int)Math.Min(count, UncompressedLength - offset);
            if (length == 0) return Array.Empty<byte>();
            if (_BufferCache != null && _BufferCache.TryGetTarget(out var cached))
                return cached.AsSpan(checked((int)offset), length).ToArray();
            var header = CommonHeader._Buffer;
            if (header.Length < 24) throw new InvalidDataException("Missing block table.");
            uint blocks = BitConverter.ToUInt32(header, 20);
            if (blocks > (header.Length - 24) / 8) throw new InvalidDataException("Truncated block table.");
            using var source = GetSourceStream();
            var result = new byte[length];
            int written = 0;
            for (int i = 0; i < blocks && written < length; ++i) {
                int entry = 24 + 8 * i;
                int size = BitConverter.ToUInt16(header, entry + 6);
                if (offset >= size) { offset -= size; continue; }
                source.Position = CommonHeader.EndOfHeader + BitConverter.ToUInt32(header, entry);
                var data = ReadBlock(source);
                if (data.Length != size) throw new InvalidDataException("Incorrect decoded block size.");
                int take = Math.Min(length - written, size - (int)offset);
                data.AsSpan((int)offset, take).CopyTo(result.AsSpan(written));
                written += take;
                offset = 0;
            }
            if (written != length) throw new InvalidDataException("Truncated file.");
            return result;
        }

        private byte[] Read(int limit = int.MaxValue) {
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
            using (var dataStream = new MemoryStream((int)Math.Min(limit, Math.Min(CommonHeader.Length, 1048576L)))) {
                for (var i = 0; i < blockCount && dataStream.Length < limit; ++i) {
                    var blockOffset = BitConverter.ToUInt32(CommonHeader._Buffer, BlockInfoOffset + i * BlockInfoLength);
                    if (blockOffset > sourceStream.Length - CommonHeader.EndOfHeader - 16)
                        throw new InvalidDataException($"Block {i} outside dat file.");
                    sourceStream.Position = CommonHeader.EndOfHeader + blockOffset;
                    ReadBlock(sourceStream, dataStream);
                }

                if (dataStream.Length > limit) dataStream.SetLength(limit);
                data = dataStream.ToArray();
            }

            return data;
        }

        #endregion
    }
}
