namespace SaintCoinach.Schema.GameData;

/// <summary>
/// CRC32 as used by SqPack: reflected polynomial 0xEDB88320, seed 0xFFFFFFFF and no final XOR
/// (often called JAMCRC). Used both for index path hashes and for sheet column fingerprints,
/// which makes the fingerprints identical to the ones EXDTools and Lumina produce.
/// </summary>
public static class Crc32
{
    private static readonly uint[] Table = BuildTable();

    private static uint[] BuildTable()
    {
        var table = new uint[256];
        for (uint i = 0; i < 256; i++)
        {
            var c = i;
            for (var k = 0; k < 8; k++)
                c = (c & 1) != 0 ? 0xEDB88320u ^ (c >> 1) : c >> 1;
            table[i] = c;
        }
        return table;
    }

    public static uint Compute(ReadOnlySpan<byte> data, uint seed = 0xFFFFFFFFu)
    {
        var crc = seed;
        foreach (var b in data)
            crc = (crc >> 8) ^ Table[(byte)(b ^ crc)];
        return crc;
    }

    /// <summary>Hash of a SqPack path segment (lower-cased ASCII).</summary>
    public static uint ComputePath(string segment)
    {
        Span<byte> buffer =
            segment.Length <= 256 ? stackalloc byte[segment.Length] : new byte[segment.Length];
        for (var i = 0; i < segment.Length; i++)
        {
            var c = segment[i];
            if (c is >= 'A' and <= 'Z')
                c = (char)(c + 0x20);
            buffer[i] = (byte)c;
        }
        return Compute(buffer);
    }
}
