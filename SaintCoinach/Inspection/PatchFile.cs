#nullable enable
using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace SaintCoinach.Inspection;

// Read-only metadata for an existing local ZiPatch. No paths are opened.
public sealed record PatchChunk(
    string Tag,
    int Offset,
    ReadOnlyMemory<byte> Body,
    uint Checksum,
    string Description,
    PatchBlock[] Blocks
)
{
    public PatchRecord? Record { get; init; }
}

public abstract record PatchRecord;

public sealed record PatchHeader(byte Version, string Kind, uint Files, PatchCounters? Counters)
    : PatchRecord;

public sealed record PatchCounters(
    uint AddDirectories,
    uint DeleteDirectories,
    ulong DeletedBytes,
    uint MinorVersion,
    uint Repository,
    uint Commands,
    uint Add,
    uint Delete,
    uint Expand,
    uint Header,
    uint File
);

public sealed record PatchOption(uint Option, uint Value) : PatchRecord;

public sealed record PatchDirectory(string Path, bool Delete) : PatchRecord;

public readonly record struct PatchFileId(ushort Main, ushort Sub, uint File);

public sealed record PatchRange(
    char Operation,
    PatchFileId File,
    long Offset,
    long Length,
    long Clear,
    ReadOnlyMemory<byte> Data
) : PatchRecord;

public sealed record PatchHeaderUpdate(
    PatchFileId File,
    char FileKind,
    char HeaderKind,
    ReadOnlyMemory<byte> Data
) : PatchRecord;

public sealed record PatchIndexUpdate(
    PatchFileId File,
    char Kind,
    bool Synonym,
    ulong Hash,
    uint Block,
    uint Count
) : PatchRecord;

public sealed record PatchInfo(byte Status, byte Version, ulong InstallSize) : PatchRecord;

public sealed record PatchTarget(
    ushort Platform,
    short Region,
    bool Debug,
    ushort Version,
    ulong Unknown1,
    ulong Unknown2
) : PatchRecord;

public sealed record PatchFileOperation(
    char Operation,
    string Path,
    ushort Repository,
    ulong Offset,
    ulong Size
) : PatchRecord;

public readonly record struct PatchBlock(int Offset, int CompressedSize, int UncompressedSize);

public static class PatchFile
{
    public static IEnumerable<PatchChunk> Read(ReadOnlyMemory<byte> data)
    {
        if (!data.Span.StartsWith(new byte[] { 145, 90, 73, 80, 65, 84, 67, 72, 13, 10, 26, 10 }))
            throw new InvalidDataException("Missing ZiPatch signature");
        var file = new AssetBuffer(data);
        int offset = 12;
        while (offset < data.Length)
        {
            int size = BinaryPrimitives.ReverseEndianness(file.ReadInt32(offset));
            string tag = file.Tag(offset + 4);
            var reader = file.Slice(offset + 8, size);
            uint checksum = BinaryPrimitives.ReverseEndianness(file.ReadUInt32(offset + 8 + size));
            uint ReadUInt32BigEndian(int recordOffset) =>
                BinaryPrimitives.ReverseEndianness(reader.ReadUInt32(recordOffset));
            ushort ReadUInt16BigEndian(int recordOffset) =>
                BinaryPrimitives.ReverseEndianness(reader.ReadUInt16(recordOffset));
            ulong Long(int recordOffset) =>
                ((ulong)ReadUInt32BigEndian(recordOffset) << 32)
                | ReadUInt32BigEndian(recordOffset + 4);
            string Path(int recordOffset, int length) =>
                Encoding.UTF8.GetString(reader.Slice(recordOffset, length).Data.Span).TrimEnd('\0');
            var blocks = new List<PatchBlock>();
            byte headerVersion = tag == "FHDR" ? reader.ReadByte(2) : (byte)0;
            PatchRecord? record = tag switch
            {
                "FHDR" => new PatchHeader(
                    headerVersion,
                    reader.Tag(4),
                    ReadUInt32BigEndian(8),
                    headerVersion == 3
                        ? new(
                            ReadUInt32BigEndian(12),
                            ReadUInt32BigEndian(16),
                            ((ulong)ReadUInt32BigEndian(24) << 32) | ReadUInt32BigEndian(20),
                            ReadUInt32BigEndian(28),
                            ReadUInt32BigEndian(32),
                            ReadUInt32BigEndian(36),
                            ReadUInt32BigEndian(40),
                            ReadUInt32BigEndian(44),
                            ReadUInt32BigEndian(48),
                            ReadUInt32BigEndian(52),
                            ReadUInt32BigEndian(56)
                        )
                        : null
                ),
                "APLY" => new PatchOption(ReadUInt32BigEndian(0), ReadUInt32BigEndian(8)),
                "ADIR" or "DELD" => new PatchDirectory(
                    Path(4, (int)ReadUInt32BigEndian(0)),
                    tag == "DELD"
                ),
                _ => null,
            };
            string description = record switch
            {
                PatchHeader h => $"v{h.Version} {h.Kind} files {h.Files}"
                    + (
                        h.Counters is { } c
                            ? $" directories +{c.AddDirectories} -{c.DeleteDirectories} deleted bytes {c.DeletedBytes} minor {c.MinorVersion} repository {c.Repository:X8}"
                                + $" commands {c.Commands} add {c.Add} delete {c.Delete} expand {c.Expand} header {c.Header} file {c.File}"
                            : ""
                    ),
                PatchOption option => $"Option {option.Option} value {option.Value}",
                PatchDirectory directory => directory.Path,
                null when tag == "SQPK" => Command(),
                _ => "",
            };
            yield return new(tag, offset, reader.Data, checksum, description, blocks.ToArray())
            {
                Record = record,
            };
            if (tag == "EOF_")
                yield break;
            offset += size + 12;

            string Command()
            {
                if (ReadUInt32BigEndian(0) != size)
                    throw new InvalidDataException("SQPK size mismatch");
                char op = (char)reader.ReadByte(4);
                PatchFileId Id() =>
                    new(ReadUInt16BigEndian(8), ReadUInt16BigEndian(10), ReadUInt32BigEndian(12));
                string FileId() =>
                    $"{ReadUInt16BigEndian(8):X4}/{ReadUInt16BigEndian(10):X4}/{ReadUInt32BigEndian(12)}";
                long Units(int recordOffset) => (long)ReadUInt32BigEndian(recordOffset) << 7;
                switch (op)
                {
                    case 'A':
                        if (Units(20) > size - 28)
                            throw new InvalidDataException("Short SQPK addition");
                        record = new PatchRange(
                            op,
                            Id(),
                            Units(16),
                            Units(20),
                            Units(24),
                            reader.Data.Slice(28, (int)Units(20))
                        );
                        return $"Add {FileId()} at {Units(16)} size {Units(20)} clear {Units(24)}";
                    case 'D':
                    case 'E':
                        record = new PatchRange(op, Id(), Units(16), Units(20), 0, default);
                        return $"{op} {FileId()} at {Units(16)} size {Units(20)}";
                    case 'H':
                        record = new PatchHeaderUpdate(
                            Id(),
                            (char)reader.ReadByte(5),
                            (char)reader.ReadByte(6),
                            reader.Slice(16, 1024).Data
                        );
                        return $"Header {FileId()} {(char)reader.ReadByte(5)} {(char)reader.ReadByte(6)}";
                    case 'I':
                        record = new PatchIndexUpdate(
                            Id(),
                            (char)reader.ReadByte(5),
                            reader.ReadByte(6) != 0,
                            Long(16),
                            ReadUInt32BigEndian(24),
                            ReadUInt32BigEndian(28)
                        );
                        return $"Index {FileId()} {(char)reader.ReadByte(5)} synonym {reader.ReadByte(6)} hash {Long(16):X16} block {ReadUInt32BigEndian(24)} count {ReadUInt32BigEndian(28)}";
                    case 'X':
                        record = new PatchInfo(reader.ReadByte(5), reader.ReadByte(6), Long(8));
                        return $"Patch status {reader.ReadByte(5)} version {reader.ReadByte(6)} install size {Long(8)}";
                    case 'T':
                        record = new PatchTarget(
                            ReadUInt16BigEndian(8),
                            (short)ReadUInt16BigEndian(10),
                            ReadUInt16BigEndian(12) != 0,
                            ReadUInt16BigEndian(14),
                            Long(16),
                            Long(24)
                        );
                        return $"Target platform {ReadUInt16BigEndian(8)} region {(short)ReadUInt16BigEndian(10)} debug {ReadUInt16BigEndian(12)} version {ReadUInt16BigEndian(14)}";
                    case 'F':
                        int n = (int)ReadUInt32BigEndian(24);
                        string path = Path(32, n);
                        if (reader.ReadByte(5) == 'A')
                        {
                            for (int recordOffset = 32 + n; recordOffset < size; )
                            {
                                int header = reader.ReadInt32(recordOffset),
                                    compressed = reader.ReadInt32(recordOffset + 8),
                                    raw = reader.ReadInt32(recordOffset + 12);
                                int payload = compressed == 32000 ? raw : compressed;
                                if (
                                    header < 16
                                    || raw < 0
                                    || payload < 0
                                    || payload > size - recordOffset - header
                                )
                                    throw new InvalidDataException("Invalid ZiPatch block");
                                blocks.Add(
                                    new(offset + 8 + recordOffset + header, compressed, raw)
                                );
                                int stride = checked(payload + 143) & ~127;
                                if (header > stride - payload)
                                    throw new InvalidDataException("Overlapping ZiPatch blocks");
                                reader.Check(recordOffset, stride);
                                recordOffset += stride;
                            }
                        }
                        record = new PatchFileOperation(
                            (char)reader.ReadByte(5),
                            path,
                            ReadUInt16BigEndian(28),
                            Long(8),
                            Long(16)
                        );
                        return $"File {(char)reader.ReadByte(5)} {path} repository {ReadUInt16BigEndian(28)} at {Long(8)} size {Long(16)}";
                    default:
                        return $"Unknown SQPK {op}";
                }
            }
        }
        throw new InvalidDataException("Missing ZiPatch EOF");
    }
}
