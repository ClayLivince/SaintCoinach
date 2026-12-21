using System.Runtime.InteropServices;

namespace SaintCoinach.Graphics
{
    [StructLayout(LayoutKind.Sequential)]
    public struct MeshPartHeader
    {
        #region Fields

        public int IndexOffset;
        public int IndexCount;
        public int AttributesMask;
        public short BoneReferenceOffset; // In ModelStruct8.Bones
        public short BoneReferenceCount; // In ModelStruct8.Bones
        #endregion
    }
}
