using System;
using System.IO;

namespace SaintCoinach.IO
{
    /// <summary>
    ///     A file inside SqPack without special attributes.
    /// </summary>
    public class FileDefault : File
    {
        #region Fields

        private readonly record struct BlockEntry(
            uint Offset,
            ushort StoredSize,
            ushort DecodedSize
        );

        private readonly Lazy<BlockEntry[]> directory;
        private WeakReference<byte[]> _BufferCache;

        #endregion

        #region Constructors

        public FileDefault(Pack pack, FileCommonHeader header)
            : base(pack, header)
        {
            directory = new Lazy<BlockEntry[]>(ReadDirectory);
        }

        #endregion

        #region Read

        private BlockEntry[] ReadDirectory()
        {
            const int tableStart = 24,
                stride = 8;
            var header = CommonHeader._Buffer;
            if (header.Length < tableStart)
                throw new InvalidDataException("Missing SqPack block table.");
            uint count = BitConverter.ToUInt32(header, 20);
            if (count > (header.Length - tableStart) / stride)
                throw new InvalidDataException("Truncated SqPack block table.");
            var entries = new BlockEntry[count];
            for (int index = 0; index < entries.Length; index++)
            {
                int offset = tableStart + stride * index;
                entries[index] = new(
                    BitConverter.ToUInt32(header, offset),
                    BitConverter.ToUInt16(header, offset + 4),
                    BitConverter.ToUInt16(header, offset + 6)
                );
            }
            return entries;
        }

        public override byte[] GetData()
        {
            byte[] buffer;

            if (_BufferCache != null && _BufferCache.TryGetTarget(out buffer))
                return buffer;

            buffer = Read();

            if (_BufferCache == null)
                _BufferCache = new WeakReference<byte[]>(buffer);
            else
                _BufferCache.SetTarget(buffer);

            return buffer;
        }

        // CommonHeader.Length counts allocated archive blocks, not the decoded payload.
        public uint UncompressedLength => CommonHeader.UncompressedLength;

        // Indexing a PAP only needs its leading clip directory. Avoid inflating the Havok payload.
        public byte[] ReadPrefix(int length)
        {
            if (length < 0)
                throw new ArgumentOutOfRangeException(nameof(length));
            if (_BufferCache != null && _BufferCache.TryGetTarget(out var cached))
                return cached.AsSpan(0, Math.Min(length, cached.Length)).ToArray();
            return Read(length);
        }

        // Block entries store the uncompressed size at +6. Skip unrelated blocks for paged viewers.
        public byte[] ReadRange(long offset, int count)
        {
            if (offset < 0 || offset > UncompressedLength)
                throw new ArgumentOutOfRangeException(nameof(offset));
            if (count < 0)
                throw new ArgumentOutOfRangeException(nameof(count));
            var length = (int)Math.Min(count, UncompressedLength - offset);
            if (length == 0)
                return Array.Empty<byte>();
            if (_BufferCache != null && _BufferCache.TryGetTarget(out var cached))
                return cached.AsSpan(checked((int)offset), length).ToArray();
            var blocks = directory.Value;
            using var source = GetSourceStream();
            var result = new byte[length];
            int written = 0;
            for (int i = 0; i < blocks.Length && written < length; ++i)
            {
                int size = blocks[i].DecodedSize;
                if (offset >= size)
                {
                    offset -= size;
                    continue;
                }
                source.Position = CommonHeader.EndOfHeader + blocks[i].Offset;
                var data = ReadBlock(source);
                if (data.Length != size)
                    throw new InvalidDataException("Incorrect decoded block size.");
                int take = Math.Min(length - written, size - (int)offset);
                data.AsSpan((int)offset, take).CopyTo(result.AsSpan(written));
                written += take;
                offset = 0;
            }
            if (written != length)
                throw new InvalidDataException("Truncated file.");
            return result;
        }

        private byte[] Read(int limit = int.MaxValue)
        {
            var blocks = directory.Value;
            using var sourceStream = GetSourceStream();
            byte[] data;
            using (
                var dataStream = new MemoryStream(
                    (int)Math.Min(limit, Math.Min(CommonHeader.Length, 1048576L))
                )
            )
            {
                for (var i = 0; i < blocks.Length && dataStream.Length < limit; ++i)
                {
                    var blockOffset = blocks[i].Offset;
                    if (blockOffset > sourceStream.Length - CommonHeader.EndOfHeader - 16)
                        throw new InvalidDataException($"Block {i} outside dat file.");
                    sourceStream.Position = CommonHeader.EndOfHeader + blockOffset;
                    ReadBlock(sourceStream, dataStream);
                }

                if (dataStream.Length > limit)
                    dataStream.SetLength(limit);
                data = dataStream.ToArray();
            }

            return data;
        }

        #endregion
    }
}
