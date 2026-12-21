using System;
using System.IO;
using Microsoft.Win32.SafeHandles;

namespace SaintCoinach.IO
{
    // Each reader owns a cursor. The Pack owns the handle and outlives its readers.
    internal sealed class DatStream : Stream
    {
        #region Fields

        private readonly SafeFileHandle _handle;
        private readonly long _length;
        private long _position;
        private bool _disposed;

        #endregion

        internal DatStream(SafeFileHandle handle, long length)
        {
            _handle = handle;
            _length = length;
        }

        #region Properties

        public override bool CanRead => !_disposed && !_handle.IsClosed;
        public override bool CanSeek => CanRead;
        public override bool CanWrite => false;
        public override long Length
        {
            get
            {
                ObjectDisposedException.ThrowIf(!CanRead, this);
                return _length;
            }
        }

        public override long Position
        {
            get
            {
                ObjectDisposedException.ThrowIf(!CanRead, this);
                return _position;
            }
            set
            {
                ObjectDisposedException.ThrowIf(!CanRead, this);
                if (value < 0)
                    throw new ArgumentOutOfRangeException(nameof(value));
                _position = value;
            }
        }

        #endregion

        public override long Seek(long offset, SeekOrigin origin)
        {
            long start = origin switch
            {
                SeekOrigin.Begin => 0,
                SeekOrigin.Current => Position,
                SeekOrigin.End => Length,
                _ => throw new ArgumentOutOfRangeException(nameof(origin)),
            };
            long next = checked(start + offset);
            if (next < 0)
                throw new IOException("Cannot seek before the beginning of a dat file.");
            return Position = next;
        }

        public override int Read(byte[] buffer, int offset, int count)
        {
            ArgumentNullException.ThrowIfNull(buffer);
            return Read(buffer.AsSpan(offset, count));
        }

        public override int Read(Span<byte> buffer)
        {
            if (_position >= Length || buffer.IsEmpty)
                return 0;
            int count = RandomAccess.Read(_handle, buffer, _position);
            _position += count;
            return count;
        }

        protected override void Dispose(bool disposing)
        {
            _disposed = true;
            base.Dispose(disposing);
        }

        public override void Flush() { }

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) =>
            throw new NotSupportedException();
    }
}
