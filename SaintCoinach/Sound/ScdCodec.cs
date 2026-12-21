namespace SaintCoinach.Sound
{
    public enum ScdCodec : int
    {
        Empty = -1,
        PCM = 1,
        MP3 = 7,
        Atrac9 = 0x16,
        None = 0x00,
        OGG = 0x06,
        MSADPCM = 0x0C,
        HCA = 0x1A,
    }
}
