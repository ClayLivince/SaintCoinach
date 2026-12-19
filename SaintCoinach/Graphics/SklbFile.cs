using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;

namespace SaintCoinach.Graphics {
    public class SklbFile {
        [StructLayout(LayoutKind.Sequential, Pack = 1)]
        public struct HeaderData {
            public uint Magic;
            public uint Format;
        }

        #region Properties
        public IO.File File { get; private set; }
        public HeaderData Header { get; private set; }
        public PapAnimation[] Animations { get; private set; }
        public byte[] HavokData { get; private set; }
        public byte[] Parameters { get; private set; }
        #endregion

        #region Constructor
        public SklbFile(IO.File file) {
            this.File = file;

            Build();
        }
        #endregion

        #region Build
        public static int ReadHavokOffset(byte[] buffer) {
            if (buffer.Length < 12 || !buffer.AsSpan().StartsWith("blks"u8))
                throw new System.IO.InvalidDataException("Invalid SKLB header.");
            bool modern = BitConverter.ToUInt16(buffer, 6) == 0x3133;
            if (modern && buffer.Length < 16)
                throw new System.IO.InvalidDataException("Truncated SKLB header.");
            int start = modern ? BitConverter.ToInt32(buffer, 12) : BitConverter.ToUInt16(buffer, 10);
            if (start < (modern ? 16 : 12) || start > buffer.Length)
                throw new System.IO.InvalidDataException("Invalid SKLB payload offset.");
            return start;
        }

        private void Build() {
            var buffer = File.GetData();
            int havokOffset = ReadHavokOffset(buffer);
            var offset = 0;
            Header = buffer.ToStructure<HeaderData>(ref offset);
            HavokData = new byte[buffer.Length - havokOffset];
            Array.Copy(buffer, havokOffset, HavokData, 0, HavokData.Length);
        }
        #endregion
    }
}
