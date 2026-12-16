using System;
using System.Collections;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;

using SaintCoinach.IO;

namespace SaintCoinach.Ex {
    public partial class PartialDataSheet<T> : IDataSheet<T> where T : IDataRow {
        #region Fields

        private readonly byte[] _buffer;
        private ConcurrentDictionary<int, T> _Rows;
        private Dictionary<int, int> _RowOffsets = new Dictionary<int, int>();

        #endregion

        #region Properties

        public IDataSheet<T> SourceSheet { get; private set; }
        public Range Range { get; private set; }
        public File File { get; private set; }
        public IEnumerable<int> Keys { get { return _RowOffsets.Keys; } }

        #endregion

        #region Constructors

        public PartialDataSheet(IDataSheet<T> sourceSheet, Range range, File file) {
            SourceSheet = sourceSheet;
            Range = range;
            File = file;

            _buffer = file.GetData();
            Build();
        }

        #endregion

        public Language Language { get { return SourceSheet.Language; } }
        public int Count { get { return _RowOffsets.Count; } }

        #region IEnumerable<T> Members

        public IEnumerator<T> GetEnumerator() {
            return new Enumerator(this);
        }

        #endregion

        #region IEnumerable Members

        IEnumerator IEnumerable.GetEnumerator() {
            return GetEnumerator();
        }

        #endregion

        #region IDataSheet Members

        public byte[] GetBuffer() {
            return _buffer;
        }

        #endregion

        #region Build

        private void Build() {
            const int HeaderLengthOffset = 0x08;

            const int EntriesOffset = 0x20;
            const int EntryLength = 0x08;

            const int EntryKeyOffset = 0x00;
            const int EntryPositionOffset = 0x04;

            var buffer = _buffer;

            if (buffer.Length < EntriesOffset || !buffer.AsSpan(0, 4).SequenceEqual("EXDF"u8))
                throw new System.IO.InvalidDataException($"Invalid or truncated EXD header in {Name}.");
            var headerLen = OrderedBitConverter.ToInt32(buffer, HeaderLengthOffset, true);
            if (headerLen < 0 || headerLen % EntryLength != 0 || headerLen > buffer.Length - EntriesOffset)
                throw new System.IO.InvalidDataException($"Invalid EXD index length {headerLen} in {Name}.");
            var count = headerLen / EntryLength;
            var currentPosition = EntriesOffset;

            _Rows = new ConcurrentDictionary<int, T>();
            for (var i = 0; i < count; ++i) {
                var key = OrderedBitConverter.ToInt32(buffer, currentPosition + EntryKeyOffset, true);
                var off = OrderedBitConverter.ToInt32(buffer, currentPosition + EntryPositionOffset, true);
                if (off < EntriesOffset + headerLen || off > buffer.Length - 6)
                    throw new System.IO.InvalidDataException($"Invalid row offset {off} in {Name}#{key}.");
                if (!_RowOffsets.TryAdd(key, off))
                    throw new System.IO.InvalidDataException($"Duplicate row {Name}#{key}.");
                if (!Range.Contains(key))
                    throw new System.IO.InvalidDataException($"{Name}: row {key} outside page [{Range.Start}, {Range.End}).");
                currentPosition += EntryLength;
            }
        }

        #endregion

        #region Factory

        protected virtual T CreateRow(int key, int offset) {
            return (T)Activator.CreateInstance(typeof(T), this, key, offset);
        }

        #endregion

        #region ISheet<T> Members

        public IEnumerable<T> GetAllRows() {
            return Keys.Select(key => this[key]);
        }

        public T this[int key] {
            get {
                if (!_RowOffsets.TryGetValue(key, out var offset))
                    throw new KeyNotFoundException($"{Name}: missing row {key}.");
                return _Rows.GetOrAdd(key, static (k, state) => state.sheet.CreateRow(k, state.offset), (sheet: this, offset));
            }
        }

        #endregion

        #region ISheet Members

        public string Name { get { return SourceSheet.Name + "_" + Range.Start; } }

        public Header Header { get { return SourceSheet.Header; } }

        public ExCollection Collection { get { return SourceSheet.Collection; } }

        public bool ContainsRow(int row) {
            return _RowOffsets.ContainsKey(row);
        }

        IRow ISheet.this[int row] { get { return this[row]; } }

        public object this[int row, int column] { get { return this[row][column]; } }

        #endregion
    }
}
