using System;
using SaintCoinach.Text;
using System.Collections.Generic;

namespace SaintCoinach.Ex {
    public abstract class DataRowBase : IDataRow {
        #region Fields

        private Dictionary<int, XivString> _strings;

        #endregion

        #region Constructors

        protected DataRowBase(IDataSheet sheet, int key, int offset) {
            Sheet = sheet;
            Key = key;
            Offset = offset;
        }

        #endregion

        public IDataSheet Sheet { get; private set; }
        ISheet IRow.Sheet { get { return Sheet; } }
        public int Key { get; private set; }
        public int Offset { get; private set; }

        #region IRow Members

        public virtual object this[int columnIndex] {
            get {
                var column = Sheet.Header.GetColumn(columnIndex);
                return column.Read(Sheet.GetBuffer(), this);
            }
        }

        internal XivString DecodeString(Column column, byte[] buffer) {
            int index = column.Index;
            var cache = System.Threading.LazyInitializer.EnsureInitialized(ref _strings);
            lock (cache) {
                if (cache.TryGetValue(index, out var text)) return text;
            }
            var bytes = DataReaders.StringDataReader.GetBytes(buffer, column, this);
            var decoded = bytes.IsEmpty ? XivString.Empty : Sheet.Collection.StringDecoder.Decode(bytes);
            lock (cache) {
                if (cache.TryAdd(index, decoded)) return decoded;
                return cache[index];
            }
        }

        public virtual object GetRaw(int columnIndex) {
            var column = Sheet.Header.GetColumn(columnIndex);
            return column.ReadRaw(Sheet.GetBuffer(), this);
        }

        public IEnumerable<object> ColumnValues() {
            var buffer = Sheet.GetBuffer();
            foreach (var column in Sheet.Header.Columns)
                yield return column.Read(buffer, this);
        }

        #endregion
    }
}
