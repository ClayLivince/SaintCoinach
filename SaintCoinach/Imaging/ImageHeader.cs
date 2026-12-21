using System;
using System.IO;

namespace SaintCoinach.Imaging
{
    /// <summary>
    ///     Header of an image file inside SqPack.
    /// </summary>
    public enum TextureKind
    {
        Unknown,
        D1 = 1,
        D2 = 2,
        D3 = 4,
        Cube = 8,
        D2Array = 64,
    }

    public class ImageHeader
    {
        #region Fields

        private readonly byte[] _Buffer;
        private readonly uint[] lodSurfaces = new uint[3];
        private readonly uint[] mipOffsets = new uint[13];
        private int[] packedLevels;

        #endregion

        #region Properties

        public uint Attributes { get; }
        public TextureKind Kind =>
            ((Attributes & 0x13c00000) >> 22) switch
            {
                1 => TextureKind.D1,
                2 => TextureKind.D2,
                4 => TextureKind.D3,
                8 => TextureKind.Cube,
                64 => TextureKind.D2Array,
                _ => TextureKind.Unknown,
            };
        public int Depth { get; }
        public int ArraySize { get; }
        public int MipCount { get; }
        public int Components => ((int)Format >> 8) & 15;
        public int BitsPerPixel => 1 << (((int)Format >> 4) & 15);

        public uint LodSurface(int index) =>
            (uint)index < 3
                ? lodSurfaces[index]
                : throw new ArgumentOutOfRangeException(nameof(index));

        public uint? MipOffset(int level) =>
            (uint)level < Math.Min(13, MipCount) ? mipOffsets[level] : null;

        public (int Width, int Height) MipSize(int level)
        {
            if ((uint)level >= 13)
                throw new ArgumentOutOfRangeException(nameof(level));
            return (Math.Max(1, Width >> level), Math.Max(1, Height >> level));
        }

        public int LevelCovering(int maxDimension)
        {
            int level = 0;
            while (
                level + 1 < Math.Min(13, MipCount)
                && Math.Max(1, Math.Max(Width, Height) >> (level + 1)) >= maxDimension
            )
                level++;
            return level;
        }

        // Some volume textures omit slices from lower levels in SqPack. TEX
        // offsets still describe the full volume, GetData concatenates stored blocks.
        internal void SetPackedLevels(int[] sizes)
        {
            if (MipCount is < 1 or > 13 || sizes.Length != MipCount)
                return;
            int[] levels = new int[MipCount + 1];
            for (int j = 0; j < MipCount; j++)
            {
                int size = sizes[j];
                if (size <= 0 || size > int.MaxValue - levels[j])
                    return;
                levels[j + 1] = levels[j] + size;
            }
            packedLevels = levels;
        }

        public ReadOnlyMemory<byte> MipData(ReadOnlyMemory<byte> pixels, int level)
        {
            if (packedLevels != null && (uint)level < MipCount && packedLevels[^1] == pixels.Length)
                return pixels[packedLevels[level]..packedLevels[level + 1]];
            if (MipOffset(level) is not uint offset || offset < 80 || offset - 80 > pixels.Length)
                throw new InvalidDataException("Invalid TEX mip offset");
            int start = (int)(offset - 80),
                end = pixels.Length;
            if (MipOffset(level + 1) is uint next && next > offset && next - 80 < end)
                end = (int)(next - 80);
            return pixels[start..end];
        }

        public int Width { get; private set; }
        public int Height { get; private set; }
        public ImageFormat Format { get; private set; }
        public long EndOfHeader { get; private set; }

        #endregion

        #region Constructor

        public ImageHeader(Stream stream)
        {
            const int Length = 0x50;

            const int FormatOffset = 0x04;
            const int WidthOffset = 0x08;
            const int HeightOffset = 0x0A;

            _Buffer = new byte[Length];
            stream.ReadExactly(_Buffer);

            Attributes = BitConverter.ToUInt32(_Buffer, 0);
            Depth = BitConverter.ToUInt16(_Buffer, 12);
            ArraySize = _Buffer[15];
            MipCount = _Buffer[14] & 127;
            for (int index = 0; index < lodSurfaces.Length; index++)
                lodSurfaces[index] = BitConverter.ToUInt32(_Buffer, 16 + 4 * index);
            for (int level = 0; level < mipOffsets.Length; level++)
                mipOffsets[level] = BitConverter.ToUInt32(_Buffer, 28 + 4 * level);
            Width = BitConverter.ToUInt16(_Buffer, WidthOffset);
            Height = BitConverter.ToUInt16(_Buffer, HeightOffset);
            Format = (ImageFormat)BitConverter.ToInt32(_Buffer, FormatOffset);
            EndOfHeader = stream.Position;
        }

        #endregion

        public byte[] GetBuffer()
        {
            var b = new byte[_Buffer.Length];
            Array.Copy(_Buffer, b, b.Length);
            return b;
        }
    }
}
