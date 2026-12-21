using System;
using System.Buffers.Binary;
using SaintCoinach.Text;

namespace SaintCoinach.Ex {
    /// <summary>Physical EXH types only. Logical converters are bypassed.</summary>
    public static class PhysicalRowExtensions {
        // Zero is often meaningful in numeric tables. Only classify blank text-bearing
        // rows here. Ignore padding and relative string offsets when testing the payload.
        internal static bool IsEmptyPlaceholder(this IDataRow row) {
            var header = row.Sheet.Header;
            var buffer = row.Sheet.GetBuffer();
            bool hasText = false;
            for (int index = 0; index < header.ColumnCount; index++) {
                var column = header.GetColumn(index);
                if (column.Type == 0) {
                    hasText = true;
                    if (!DataReaders.StringDataReader.GetBytes(buffer, column, row).IsEmpty)
                        return false;
                } else if (column.Type is >= 0x19 and <= 0x20) {
                    if (row.ReadBoolean(index)) return false;
                } else if (buffer.AsSpan(row.Offset + column.Offset, column.Reader.Length).ContainsAnyExcept((byte)0)) {
                    return false;
                }
            }
            return hasText;
        }

        private static Column Require(IDataRow row, int index, int type) {
            if (row is Variant2.DataRow)
                throw new InvalidOperationException($"{row.Sheet.Name}#{row.Key}: select a subrow first.");
            var column = row.Sheet.Header.GetColumn(index);
            if (column.Type != type && !(type == 1 && column.Type is >= 0x19 and <= 0x20))
                throw new InvalidCastException($"{row.Sheet.Name}#{row.Key} column {index}: expected EXH 0x{type:X2}, found {column.Reader.Name} (0x{column.Type:X2}).");
            return column;
        }

        private static ReadOnlySpan<byte> Field(IDataRow row, int index, int type) {
            var column = Require(row, index, type);
            return row.Sheet.GetBuffer().AsSpan(checked(row.Offset + column.Offset), column.Reader.Length);
        }

        public static bool ReadBoolean(this IDataRow row, int index) {
            var column = Require(row, index, 1);
            byte value = row.Sheet.GetBuffer()[row.Offset + column.Offset];
            return column.Type == 1 ? value != 0 : (value & (1 << (column.Type - 0x19))) != 0;
        }

        public static sbyte ReadSByte(this IDataRow row, int index) => unchecked((sbyte)Field(row, index, 2)[0]);
        public static byte ReadByte(this IDataRow row, int index) => Field(row, index, 3)[0];
        public static short ReadInt16(this IDataRow row, int index) => BinaryPrimitives.ReadInt16BigEndian(Field(row, index, 4));
        public static ushort ReadUInt16(this IDataRow row, int index) => BinaryPrimitives.ReadUInt16BigEndian(Field(row, index, 5));
        public static int ReadInt32(this IDataRow row, int index) => BinaryPrimitives.ReadInt32BigEndian(Field(row, index, 6));
        public static uint ReadUInt32(this IDataRow row, int index) => BinaryPrimitives.ReadUInt32BigEndian(Field(row, index, 7));
        public static float ReadSingle(this IDataRow row, int index) => BinaryPrimitives.ReadSingleBigEndian(Field(row, index, 9));
        public static long ReadInt64(this IDataRow row, int index) => BinaryPrimitives.ReadInt64BigEndian(Field(row, index, 10));
        public static ulong ReadUInt64(this IDataRow row, int index) => BinaryPrimitives.ReadUInt64BigEndian(Field(row, index, 11));

        public static XivString ReadString(this IDataRow row, int index) {
            Require(row, index, 0);
            return (XivString)row.GetRaw(index);
        }

        public static ReadOnlySpan<byte> ReadStringBytes(this IDataRow row, int index) {
            var column = Require(row, index, 0);
            return DataReaders.StringDataReader.GetBytes(row.Sheet.GetBuffer(), column, row);
        }
    }
}
