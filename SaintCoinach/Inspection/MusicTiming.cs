#nullable enable
using System;
using System.Buffers.Binary;
using SaintCoinach.IO;
using SaintCoinach.Sound;

namespace SaintCoinach.Inspection;

// Music and orchestrion rolls are independently encoded. Compare sample positions, not byte sizes.
public readonly record struct MusicTiming(int Rate, long Samples)
{
    public static MusicTiming? Read(FileDefault file)
    {
        var header = file.ReadPrefix(8192);
        if (header.Length < 16 || !header.AsSpan(0, 8).SequenceEqual("SEDBSSCF"u8))
            return null;
        int ReadInt(int position) =>
            BinaryPrimitives.ReadInt32LittleEndian(header.AsSpan(position));
        int directory = BinaryPrimitives.ReadUInt16LittleEndian(header.AsSpan(14));
        if (
            directory > header.Length - 16
            || BinaryPrimitives.ReadUInt16LittleEndian(header.AsSpan(directory + 4)) != 1
        )
            return null;
        int table = ReadInt(directory + 12);
        if (table <= 0 || table > header.Length - 4)
            return null;
        int entry = ReadInt(table);
        if (entry <= 0 || entry > header.Length - 80)
            return null;
        int rate = ReadInt(entry + 8);
        int size = ReadInt(entry);
        if (rate <= 0 || size <= 0)
            return null;
        int extra = entry + 32;
        if ((ReadInt(entry + 28) & 1) != 0)
        {
            int chunk = ReadInt(extra + 4);
            if (chunk < 8 || chunk > header.Length - extra - 48)
                return null;
            extra += chunk;
        }
        if ((ScdCodec)ReadInt(entry + 12) == ScdCodec.HCA)
        {
            var hca = header.AsSpan(extra + 24);
            if (!hca[..3].SequenceEqual("HCA"u8) || !hca.Slice(8, 3).SequenceEqual("fmt"u8))
                return null;
            long frames = BinaryPrimitives.ReadUInt32BigEndian(hca[16..]);
            int delay = BinaryPrimitives.ReadUInt16BigEndian(hca[20..]);
            int padding = BinaryPrimitives.ReadUInt16BigEndian(hca[22..]);
            return new(rate, frames * 1024 - delay - padding);
        }
        if ((ScdCodec)ReadInt(entry + 12) != ScdCodec.OGG)
            return null;
        int vorbisHeader = ReadInt(extra + 20);
        int seekSize = ReadInt(extra + 16);
        long end = extra + 32L + seekSize + vorbisHeader + size;
        if (vorbisHeader <= 0 || seekSize < 0 || end > file.UncompressedLength)
            return null;
        // Only the final Ogg page is needed for the exact PCM granule.
        int length = Math.Min(16384, size);
        var tail = file.ReadRange(end - length, length);
        if (
            (ScdOggCryptType)BinaryPrimitives.ReadInt16LittleEndian(header.AsSpan(extra))
            == ScdOggCryptType.FullXorUsingTable
        )
            ScdOggEntry.DecodeRange(tail, size, checked(vorbisHeader + size - length));
        int page = tail.AsSpan().LastIndexOf("OggS"u8);
        if (page < 0 || page > tail.Length - 27 || (tail[page + 5] & 4) == 0)
            return null;
        return new(rate, BinaryPrimitives.ReadInt64LittleEndian(tail.AsSpan(page + 6)));
    }
}
