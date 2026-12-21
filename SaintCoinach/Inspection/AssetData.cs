#nullable enable
using System;
using System.Linq;
using SaintCoinach.Imaging;
using SC = SaintCoinach.IO;

namespace SaintCoinach.Inspection;

public enum AssetKind
{
    Other,
    Pap,
    Avfx,
    Uld,
    Scd,
}

public static class AssetData
{
    public static AssetKind Identify(ReadOnlySpan<byte> bytes) =>
        bytes.StartsWith("pap "u8) || Graphics.PapFile.IsLegacy(bytes) ? AssetKind.Pap
        : bytes.StartsWith("XFVA"u8) ? AssetKind.Avfx
        : bytes.StartsWith("uldh"u8) ? AssetKind.Uld
        : bytes.StartsWith("SEDBSSCF"u8) ? AssetKind.Scd
        : AssetKind.Other;

    public static byte[] Extract(SC.File file)
    {
        if (file is ImageFile image)
        {
            var header = image.ImageHeader.GetBuffer();
            var data = image.GetData();
            var result = new byte[checked(header.Length + data.Length)];
            header.CopyTo(result, 0);
            data.CopyTo(result, header.Length);
            return result;
        }
        if (file is SaintCoinach.Graphics.ModelFile model)
            return UnpackModel(model);
        return file.GetData();
    }

    // SqPack stores the MDL header fields separately from the 11 compressed streams.
    // Rebuild it in on-disk order (stack, runtime, then vertex/edge/index for each LOD).
    static byte[] UnpackModel(SaintCoinach.Graphics.ModelFile model)
    {
        var meta = model.CommonHeader.GetBuffer();
        var chunks = Enumerable.Range(0, 11).Select(model.GetPart).ToArray();
        var bytes = new byte[checked(68 + chunks.Sum(p => p.Length))];
        int offset = 68;
        void Put(int where, uint value) =>
            System.Buffers.Binary.BinaryPrimitives.WriteUInt32LittleEndian(
                bytes.AsSpan(where),
                value
            );
        void Append(byte[] part)
        {
            part.CopyTo(bytes, offset);
            offset += part.Length;
        }
        Put(0, model.Version);
        Put(4, (uint)chunks[0].Length);
        Put(8, (uint)chunks[1].Length);
        meta.AsSpan(0xC8, 4).CopyTo(bytes.AsSpan(12));
        meta.AsSpan(0xCC, 4).CopyTo(bytes.AsSpan(64));
        Append(chunks[0]);
        Append(chunks[1]);
        for (int i = 0; i < 3; i++)
        {
            var vertex = chunks[2 + i];
            var index = chunks[8 + i];
            if (vertex.Length > 0)
                Put(16 + 4 * i, (uint)offset);
            Put(40 + 4 * i, (uint)vertex.Length);
            Append(vertex);
            Append(chunks[5 + i]);
            if (index.Length > 0)
                Put(28 + 4 * i, (uint)offset);
            Put(52 + 4 * i, (uint)index.Length);
            Append(index);
        }
        return bytes;
    }
}
