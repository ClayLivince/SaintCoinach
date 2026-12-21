#nullable enable
using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace SaintCoinach.Inspection;

public sealed partial class AssetInspector
{
    AssetNode[] CameraShake()
    {
        int table = ReadInt32(0);
        return
        [
            Table(
                "Camera shake",
                table,
                ReadInt32(4),
                80,
                (offset, i) =>
                    new(
                        $"Track {i}   flags {ReadUInt32(offset):X8}   scale {ReadSingle(offset + 4)}",
                        () =>
                            [
                                Table(
                                    "Parameters",
                                    offset + 8,
                                    16,
                                    4,
                                    (recordOffset, j) => new($"#{j}   {ReadSingle(recordOffset)}")
                                ),
                                Table(
                                    "Samples",
                                    ResolveOffset(offset, offset + 72),
                                    ReadInt32(offset + 76),
                                    16,
                                    (recordOffset, j) => new($"#{j}   {Hex(recordOffset, 16)}")
                                ),
                            ]
                    )
            ),
        ];
    }

    // UGD is shared by unrelated tables. Dispatch only identified layouts.
    AssetNode[]? UiData(string stem)
    {
        if (stem == "uicolordata" && Tag(0) == "clrd")
            return
            [
                Table(
                    "UI palettes",
                    16,
                    ReadInt32(8),
                    256,
                    (offset, i) =>
                        Table(
                            $"Palette {ReadInt32(offset)}",
                            offset + 16,
                            ReadUInt16(offset + 10),
                            4,
                            (recordOffset, j) => new($"#{j}   {Hex(recordOffset, 4)}")
                        )
                ),
            ];
        if (stem == "creditcastdata" && Size == 2 + 4 * ReadUInt16(0))
            return
            [
                Table(
                    "Cast",
                    2,
                    ReadUInt16(0),
                    4,
                    (offset, i) => new($"#{i}   {ReadUInt16(offset)}   {ReadUInt16(offset + 2)}")
                ),
            ];
        if (stem.StartsWith("creditstaffback") && Size == 2 + 10 * ReadUInt16(0))
            return
            [
                Table(
                    "Credit backgrounds",
                    2,
                    ReadUInt16(0),
                    10,
                    (offset, i) =>
                        new(
                            $"#{ReadUInt16(offset)}   {ReadUInt16(offset + 2)} – {ReadUInt16(offset + 4)}   {ReadUInt32(offset + 6)}"
                        )
                ),
            ];
        if (stem.StartsWith("creditstaffdata"))
            return
            [
                new($"Credits   {ReadByte(0)}"),
                .. Records(
                    3,
                    ReadUInt16(1),
                    Size,
                    offset => 12 + ReadByte(offset + 7),
                    (offset, i) =>
                        new(
                            $"#{ReadUInt16(offset)}   {ReadUInt16(offset + 2)}   {Hex(offset + 4, 3)}   {Text(offset + 8, ReadByte(offset + 7))}"
                        )
                ),
            ];
        if (stem.StartsWith("creditstaffinfo"))
        {
            int recordOffset = 1 + 13 * ReadByte(0);
            return
            [
                Table(
                    "Credit layouts",
                    1,
                    ReadByte(0),
                    13,
                    (offset, i) => new($"#{ReadByte(offset)}   {Hex(offset + 1, 12)}")
                ),
                Table(
                    "Credit styles",
                    recordOffset + 1,
                    ReadByte(recordOffset),
                    3,
                    (offset, i) =>
                        new(
                            $"#{ReadByte(offset)}   {ReadByte(offset + 1)}   {ReadByte(offset + 2)}"
                        )
                ),
            ];
        }
        return null;
    }

    AssetNode[] MotionLines()
    {
        int n = ReadByte(9);
        return
        [
            new($"Motion lines   v{ReadUInt32(4):X8}"),
            .. Records(
                32,
                n,
                Size,
                offset => 17 + ReadByte(offset + 16) * 16,
                (offset, i) =>
                    Table(
                        $"Line {ReadByte(offset + 14)}   {ReadUInt16(offset + 12)}   flags {Hex(offset, 12)}   mode {ReadByte(offset + 15)}",
                        offset + 17,
                        ReadByte(offset + 16),
                        16,
                        (recordOffset, j) => new(Text(recordOffset, 16))
                    )
            ),
        ];
    }

    AssetNode[] PapLoadTable()
    {
        int dirs = ReadInt32(8),
            names = ReadInt32(12),
            rows = ReadUInt16(0),
            end = 16 + rows * 12;
        if (dirs < end || names < dirs || names > Size)
            throw new InvalidDataException("Invalid PLT pools");
        var pool = new AssetBuffer(bytes.AsMemory(names));
        return
        [
            Table(
                "Animations",
                16,
                rows,
                12,
                (offset, i) => new($"#{i}   {Hex(offset, 8)}   {pool.Text(ReadInt32(offset + 8))}")
            ),
            new($"Additional data   {dirs - end} bytes   @ 0x{end:X}"),
            Values(
                "Directories",
                Encoding
                    .UTF8.GetString(bytes, dirs, names - dirs)
                    .Split('\0', StringSplitOptions.RemoveEmptyEntries)
            ),
        ];
    }

    AssetNode[] Score()
    {
        int n = ReadByte(5);
        CheckRange(16, (n + 1) * 4);
        int header = ReadInt32(16);
        CheckRange(header, 32);
        return
        [
            new($"MSBF   length {ReadUInt32(8)}   header {Hex(header, 32)}"),
            .. AssetNode.Pages(
                n,
                i =>
                {
                    int offset = ReadInt32(20 + 4 * i),
                        end = i == n - 1 ? Size : ReadInt32(24 + 4 * i);
                    CheckRange(offset, end - offset);
                    if (end - offset < 16 || ReadInt32(offset + 4) > (end - offset - 16) / 16)
                        throw new InvalidDataException("Invalid score track");
                    return Table(
                        $"Track {i}   {Hex(offset, 4)}",
                        offset + 16,
                        ReadInt32(offset + 4),
                        16,
                        (recordOffset, j) =>
                            new(
                                $"#{j}   note {ReadByte(recordOffset + 1)}   start {ReadUInt32(recordOffset + 4)}   duration {ReadUInt32(recordOffset + 8)}   {Hex(recordOffset, 4)}   {ReadUInt32(recordOffset + 12)}"
                            )
                    );
                }
            ),
        ];
    }

    AssetNode[] Png()
    {
        if (!bytes.AsSpan().StartsWith(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 }))
            throw new InvalidDataException("Invalid PNG signature");
        int Big(int offset) =>
            BinaryPrimitives.ReadInt32BigEndian(bytes.AsSpan(CheckRange(offset, 4)));
        var result = new List<AssetNode>();
        for (int offset = 8; offset < Size; )
        {
            int n = Big(offset);
            if (n < 0 || n > Size - offset - 12 || result.Count >= 100000)
                throw new InvalidDataException("Invalid PNG chunk");
            string tag = Tag(offset + 4);
            if (tag == "IHDR" && n == 13)
                result.Add(
                    new(
                        $"PNG   {Big(offset + 8)} Ã— {Big(offset + 12)}   depth {ReadByte(offset + 16)}   color type {ReadByte(offset + 17)}"
                    )
                );
            result.Add(new($"{tag}   {n} bytes   CRC {Big(offset + 8 + n):X8}"));
            if (tag == "IEND")
                return result.ToArray();
            offset += 12 + n;
        }
        throw new InvalidDataException("Missing IEND");
    }

    AssetNode[] ExcelHeader()
    {
        int Short(int offset) =>
            BinaryPrimitives.ReadUInt16BigEndian(bytes.AsSpan(CheckRange(offset, 2)));
        int Big(int offset) =>
            BinaryPrimitives.ReadInt32BigEndian(bytes.AsSpan(CheckRange(offset, 4)));
        int columns = Short(8),
            pages = Short(10);
        return
        [
            new($"EXHF   version {Short(4)}   row size {Short(6)}   rows {Big(20)}"),
            Table(
                "Columns",
                32,
                columns,
                4,
                (offset, i) => new($"#{i}   type {Short(offset)}   offset {Short(offset + 2)}")
            ),
            Table(
                "Pages",
                32 + 4 * columns,
                pages,
                8,
                (offset, i) => new($"#{i}   start {Big(offset)}   count {Big(offset + 4)}")
            ),
            Table(
                "Languages",
                32 + 4 * columns + 8 * pages,
                Short(12),
                2,
                (offset, i) => new($"#{i}   {ReadByte(offset)}")
            ),
        ];
    }
}
