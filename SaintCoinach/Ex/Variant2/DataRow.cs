using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace SaintCoinach.Ex.Variant2 {
    public class DataRow : DataRowBase {
        const int MetadataLength = 0x06;

        private volatile bool _IsRead;

        private Dictionary<int, SubRow> _SubRows = new Dictionary<int, SubRow>();

        public int Length { get; private set; }
        public int SubRowCount { get; private set; }

        public IEnumerable<int> SubRowKeys {
            get {
                if (!_IsRead) Read();
                return _SubRows.Keys;
            }
        }
        public IEnumerable<SubRow> SubRows {
            get {
                if (!_IsRead) Read();
                return _SubRows.Values;
            }
        }

        public bool TryGetSubRow(int key, out SubRow value) {
            if (!_IsRead) Read();
            return _SubRows.TryGetValue(key, out value);
        }

        public SubRow GetSubRow(int key) {
            if (!_IsRead) Read();
            return _SubRows[key];
        }

        #region Constructors

        public DataRow(IDataSheet sheet, int key, int offset) : base(sheet, key, offset + MetadataLength) {
            var b = sheet.GetBuffer();
            if (offset < 0 || offset > b.Length - MetadataLength) throw new System.IO.InvalidDataException($"Invalid subrow offset {offset}.");

            Length = OrderedBitConverter.ToInt32(b, offset, true);
            SubRowCount = OrderedBitConverter.ToUInt16(b, offset + 4, true);
        }

        #endregion

        protected virtual void Read() {
            lock (_SubRows) {
                if (_IsRead) return;
                ReadSubRows();
                _IsRead = true;
            }
        }

        private void ReadSubRows() {
            _SubRows.Clear();

            var h = Sheet.Header;
            var b = Sheet.GetBuffer();
            var o = Offset;
            var required = (2L + h.FixedSizeDataLength) * SubRowCount;
            if (required > Length || Length > b.Length - (long)o)
                throw new System.IO.InvalidDataException($"Invalid subrow span at {o}.");
            for(var i = 0; i < SubRowCount; ++i) {
                var key = OrderedBitConverter.ToUInt16(b, o, true);
                o += 2;

                var r = new SubRow(this, key, o);
                if (!_SubRows.TryAdd(key, r))
                    throw new InvalidDataException($"{h.Name}#{Key}: duplicate subrow {key}.");

                o += h.FixedSizeDataLength;
            }

        }
        
        public override object this[int column] => throw new InvalidOperationException("Cannot get column on Variant 2 DataRow. Use GetSubRow instead.");

        public override object GetRaw(int column) {
            throw new InvalidOperationException("Cannot get column on Variant 2 DataRow. Use GetSubRow instead.");
        }
    }
}
