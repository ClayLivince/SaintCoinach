using System.Runtime.InteropServices;

namespace SaintCoinach.Graphics
{
    [StructLayout(LayoutKind.Sequential)]
    public struct BoneList
    {
        #region Fields

        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 0x40)]
        public ushort[] Bones;

        public uint ActualCount;

        #endregion
    }
}
