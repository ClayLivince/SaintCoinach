using System;
using System.Runtime.InteropServices;

namespace SaintCoinach.Graphics
{
    public class SklbFile
    {
        [StructLayout(LayoutKind.Sequential, Pack = 1)]
        public struct HeaderData
        {
            #region Fields

            public uint Magic;
            public uint Format;

            #endregion
        }

        #region Properties
        public IO.File File { get; private set; }
        public HeaderData Header { get; private set; }
        public Inspection.SkeletonData Skeleton { get; private set; }

        public Inspection.SkeletonRig ReadRig() => Skeleton.ReadRig();

        public PapAnimation[] Animations { get; private set; } = Array.Empty<PapAnimation>();
        public byte[] HavokData { get; private set; }
        public byte[] Parameters { get; private set; }
        #endregion

        #region Constructor
        public SklbFile(IO.File file)
        {
            this.File = file;

            Build();
        }
        #endregion

        #region Build
        public static Inspection.SkeletonData Read(ReadOnlyMemory<byte> data) =>
            Inspection.SkeletonData.Read(data);

        public static int ReadHavokOffset(byte[] buffer)
        {
            if (buffer.Length < 12 || !buffer.AsSpan().StartsWith("blks"u8))
                throw new System.IO.InvalidDataException("Invalid SKLB header.");
            bool modern = BitConverter.ToUInt16(buffer, 6) == 0x3133;
            if (modern && buffer.Length < 16)
                throw new System.IO.InvalidDataException("Truncated SKLB header.");
            int start = modern
                ? BitConverter.ToInt32(buffer, 12)
                : BitConverter.ToUInt16(buffer, 10);
            if (start < (modern ? 16 : 12) || start > buffer.Length)
                throw new System.IO.InvalidDataException("Invalid SKLB payload offset.");
            return start;
        }

        private void Build()
        {
            var buffer = File.GetData();
            Skeleton = Read(buffer);
            var offset = 0;
            Header = buffer.ToStructure<HeaderData>(ref offset);
            HavokData = Skeleton.Havok.ToArray();
        }
        #endregion
    }
}
