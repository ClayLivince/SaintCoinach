using System.Runtime.InteropServices;

namespace SaintCoinach.Sound
{
    [StructLayout(LayoutKind.Sequential)]
    public struct ScdEntryHeader
    {
        #region Fields

        public int DataSize;
        public int ChannelCount;
        public int Frequency;
        public ScdCodec Codec;
        public int LoopStartSample;
        public int LoopEndSample;
        public int SamplesOffset;

        // A single word on disk. Bit zero announces a MARK chunk.
        public uint AuxFlags;

        #endregion
    }
}
