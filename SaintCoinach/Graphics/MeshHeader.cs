using System.Runtime.InteropServices;

namespace SaintCoinach.Graphics
{
    [StructLayout(LayoutKind.Sequential)]
    public struct MeshHeader
    {
        #region Fields

        public int VertexCount;
        public int IndexCount;
        public short MaterialIndex;
        public short PartOffset;
        public short PartCount;
        public short BoneListIndex;
        public int IndexBufferOffset;

        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 3)]
        public int[] VertexOffsets;

        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 3)]
        public byte[] BytesPerVertexPerBuffer;
        public byte VertexBufferCount;

        #endregion
    }
}
