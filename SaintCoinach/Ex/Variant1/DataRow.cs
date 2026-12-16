using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace SaintCoinach.Ex.Variant1 {
    public class DataRow : DataRowBase {
        const int MetadataLength = 0x06;

        public int Length { get; private set; }

        #region Constructors

        public DataRow(IDataSheet sheet, int key, int offset) : base(sheet, key, offset + MetadataLength) {
            var b = sheet.GetBuffer();
            if (offset < 0 || offset > b.Length - MetadataLength) throw new InvalidDataException($"Invalid row offset {offset}.");

            Length = OrderedBitConverter.ToInt32(b, offset, true);
            if (Length < sheet.Header.FixedSizeDataLength || Length > b.Length - (long)Offset)
                throw new InvalidDataException($"Invalid row length {Length} at {offset}.");
            var c = OrderedBitConverter.ToInt16(b, offset + 4, true);
            if (c != 1) throw new InvalidDataException();
        }

        #endregion
    }
}
