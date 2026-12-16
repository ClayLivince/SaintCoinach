using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.Serialization;
using System.Text;
using System.Threading.Tasks;

namespace SaintCoinach.Xiv {
    [Serializable]
    public struct Quad {
        public short Value1;
        public short Value2;
        public short Value3;
        public short Value4;

        public Quad(long data) {
            Value1 = (short)data;
            Value2 = (short)(data >> 16);
            Value3 = (short)(data >> 32);
            Value4 = (short)(data >> 48);
        }

        public static Quad FromValue(object value) => value switch {
            Quad quad => quad,
            ulong bits => new Quad(unchecked((long)bits)),
            long bits => new Quad(bits),
            _ => throw new InvalidCastException($"Expected a 64-bit model value, got {value?.GetType().Name ?? "null"}.")
        };

        public static Quad Read(byte[] buffer, int offset, bool bigEndian) {
            var data = OrderedBitConverter.ToInt64(buffer, offset, bigEndian);
            return new Quad(data);
        }

        public override string ToString() {
            return Value1 + ", " + Value2 + ", " + Value3 + ", " + Value4;
        }

        public Int64 ToInt64() {
            return (ushort)Value1 | ((long)(ushort)Value2 << 16) | ((long)(ushort)Value3 << 32) | ((long)(ushort)Value4 << 48);
        }

        public bool IsEmpty {
            get { return Value1 == 0 && Value2 == 0 && Value3 == 0 && Value4 == 0; }
        }

        #region Operators

        public static bool operator==(Quad lhs, Quad rhs) {
            return rhs.Value1 == lhs.Value1 && rhs.Value2 == lhs.Value2 && rhs.Value3 == lhs.Value3 && rhs.Value4 == lhs.Value4;
        }

        public static bool operator!=(Quad lhs, Quad rhs) {
            return rhs.Value1 != lhs.Value1 || rhs.Value2 != lhs.Value2 || rhs.Value3 != lhs.Value3 || rhs.Value4 != lhs.Value4;
        }

        public override bool Equals(object obj) {
            if (obj is Quad)
                return (Quad)obj == this;
            return false;
        }

        public override int GetHashCode() {
            return ToInt64().GetHashCode();
        }

        #endregion
    }
}
