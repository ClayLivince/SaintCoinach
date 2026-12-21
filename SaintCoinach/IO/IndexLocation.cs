namespace SaintCoinach.IO
{
    internal static class IndexLocation
    {
        // Bit 0 marks a collision entry. Bits 1..3 select dat0..7.
        internal static (byte Dat, long Offset, bool Collision) Decode(uint encoded) =>
            ((byte)((encoded >> 1) & 7), (long)(encoded & 0xfffffff0u) << 3, (encoded & 1) != 0);
    }
}
