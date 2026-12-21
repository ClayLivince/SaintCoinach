#nullable enable
using System;
using System.IO;

namespace SaintCoinach.Inspection;

// Benchmark modweight.mdw contains count-prefixed sequences, with no names or IDs.
public sealed record MdwFile(float[][] Weights)
{
    public static MdwFile Read(ReadOnlyMemory<byte> data)
    {
        var reader = new AssetBuffer(data);
        int offset = 4;
        var groups = reader.Rows(
            4,
            reader.ReadInt32(0),
            4,
            _ =>
            {
                int count = reader.ReadInt32(offset);
                offset += 4;
                var values = reader.Rows(offset, count, 4, reader.ReadSingle);
                offset += 4 * count;
                return values;
            }
        );
        if (offset != data.Length)
            throw new InvalidDataException("Trailing MDW data");
        return new(groups);
    }
}
