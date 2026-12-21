using System.Runtime.InteropServices;

namespace SaintCoinach.Imaging
{
    // TODO: Come up with a better name for this.
    [StructLayout(LayoutKind.Sequential)]
    public struct GftdEntry
    {
        #region Fields

        public short Id;
        public short X;
        public short Y;
        public short Width;
        public short Height;
        public short Unknown1;
        public short Unknown2;
        public short Unknown3;

        #endregion
    }
}
