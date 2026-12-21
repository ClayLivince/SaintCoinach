using System.Runtime.InteropServices;

namespace SaintCoinach.Sound
{
    [StructLayout(LayoutKind.Sequential)]
    public struct ScdHeader
    {
        #region Fields

        public ushort SoundCount;
        public ushort TrackCount;
        public short EntryCount;
        public short UnidentifiedAt06;
        public int TableOffset08;
        public int EntryTableOffset;
        public int TableOffset10;
        public int TableOffset14;
        public int TableOffset18;

        #endregion
    }
}
