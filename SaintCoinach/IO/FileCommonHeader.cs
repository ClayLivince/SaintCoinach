using System;
using System.IO;

namespace SaintCoinach.IO
{
    /// <summary>
    ///     Shared header for a file inside SqPack.
    /// </summary>
    public class FileCommonHeader
    {
        #region Fields

        internal byte[] _Buffer;

        #endregion

        #region Properties

        public IIndexFile Index { get; private set; }
        public FileType FileType { get; private set; }
        public uint UncompressedLength { get; private set; }
        public long Length { get; private set; }
        public long EndOfHeader { get; private set; }

        #endregion

        #region Constructors

        public FileCommonHeader(IIndexFile index, Stream stream)
        {
            if (index == null)
                throw new ArgumentNullException("index");
            if (stream == null)
                throw new ArgumentNullException("stream");

            Index = index;

            Read(stream);
        }

        #endregion

        public byte[] GetBuffer()
        {
            var b = new byte[_Buffer.Length];
            Array.Copy(_Buffer, b, b.Length);
            return b;
        }

        #region Read

        private void Read(Stream stream)
        {
            const int FileTypeOffset = 0x04;
            const int FileLengthOffset = 0x10;
            const int FileLengthShift = 7;

            if (!stream.CanSeek)
                throw new NotSupportedException("Stream must be able to seek.");

            // A typical SqPack header fits in one 128-byte unit.
            var start = stream.Position;
            var available = stream.Length - start;
            if (available < FileLengthOffset + sizeof(uint))
                throw new InvalidDataException($"Truncated SqPack header at {start}.");
            _Buffer = new byte[(int)Math.Min(128, available)];
            stream.ReadExactly(_Buffer);

            var length = BitConverter.ToInt32(_Buffer, 0);
            if (length < FileLengthOffset + sizeof(uint) || length > available)
                throw new InvalidDataException(
                    $"Invalid SqPack header length {length} at {start}."
                );
            var consumed = _Buffer.Length;
            Array.Resize(ref _Buffer, length);
            if (length > consumed)
                stream.ReadExactly(_Buffer, consumed, length - consumed);
            else if (length < consumed)
                stream.Position = start + length;

            UncompressedLength = BitConverter.ToUInt32(_Buffer, 8);
            FileType = (FileType)BitConverter.ToInt32(_Buffer, FileTypeOffset);
            Length = (long)BitConverter.ToUInt32(_Buffer, FileLengthOffset) << FileLengthShift;
            EndOfHeader = stream.Position;
        }

        #endregion
    }
}
