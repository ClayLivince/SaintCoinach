using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using SaintCoinach.IO;
using File = SaintCoinach.IO.File;

namespace SaintCoinach.Imaging
{
    /// <summary>
    ///     Image file stored inside SqPack.
    /// </summary>
    public class ImageFile : File
    {
        #region Fields

        private readonly record struct MipEntry(
            int Offset,
            int StoredSize,
            int Size,
            int FirstBlock,
            int BlockCount
        );

        private readonly MipEntry[] mipEntries = [];
        private readonly ushort[] blockSizes = [];
        private readonly byte[] inlinePixels;
        private WeakReference<byte[]> _BufferCache;
        private WeakReference<Image> _ImageCache;

        #endregion

        #region Properties

        public ImageHeader ImageHeader { get; private set; }
        public int Width
        {
            get { return ImageHeader.Width; }
        }
        public int Height
        {
            get { return ImageHeader.Height; }
        }
        public ImageFormat Format
        {
            get { return ImageHeader.Format; }
        }

        #endregion

        #region Constructors

        public ImageFile(Pack pack, FileCommonHeader commonHeader)
            : base(pack, commonHeader)
        {
            using var stream = GetSourceStream();
            stream.Position = CommonHeader.EndOfHeader;
            ImageHeader = new ImageHeader(stream);
            (mipEntries, blockSizes) = ReadDirectory(commonHeader._Buffer);
            if (ImageHeader.Kind == TextureKind.D3 && mipEntries.Length == ImageHeader.MipCount)
                ImageHeader.SetPackedLevels(Array.ConvertAll(mipEntries, mip => mip.Size));
        }

        // For atex texture files
        public ImageFile(FileDefault file)
            : base(file.Pack, file.CommonHeader)
        {
            var data = file.GetData();

            var stream = new MemoryStream(data);
            ImageHeader = new ImageHeader(stream);
            var imgData = new byte[data.Length - ImageHeader.EndOfHeader];
            Array.Copy(data, ImageHeader.EndOfHeader, imgData, 0, imgData.Length);
            inlinePixels = imgData;
        }

        #endregion

        #region Read

        public Image GetImage()
        {
            if (_ImageCache != null && _ImageCache.TryGetTarget(out var image))
                return image;

            image = ImageConverter.Convert(this);

            if (_ImageCache == null)
                _ImageCache = new WeakReference<Image>(image);
            else
                _ImageCache.SetTarget(image);

            return image;
        }

        public override byte[] GetData()
        {
            if (inlinePixels != null)
                return inlinePixels;
            if (_BufferCache != null && _BufferCache.TryGetTarget(out var buffer))
                return buffer;

            buffer = Read();

            if (_BufferCache == null)
                _BufferCache = new WeakReference<byte[]>(buffer);
            else
                _BufferCache.SetTarget(buffer);

            return buffer;
        }

        public int Levels => Math.Clamp(MipCount, 1, 13);

        public int Layers(int level)
        {
            if ((uint)level >= Levels)
                throw new ArgumentOutOfRangeException(nameof(level));
            return ImageHeader.Kind switch
            {
                TextureKind.Cube => 6,
                TextureKind.D3 => Math.Max(1, Depth >> level),
                TextureKind.D2Array => Math.Max(1, ImageHeader.ArraySize),
                _ => 1,
            };
        }

        public int MipCount => ImageHeader.MipCount;
        public int Depth => Math.Max(1, ImageHeader.Depth);

        // SqPack texture records point at compressed mip ranges, while TEX offsets
        // refer to decompressed bytes. Keep array and volume slices together.
        public byte[] ReadMip(int level, System.Threading.CancellationToken token)
        {
            if (level < 0 || level >= MipCount || level >= 13 || inlinePixels != null)
                throw new ArgumentOutOfRangeException(nameof(level));
            if (mipEntries.Length != MipCount)
                throw new InvalidDataException("Mismatched mip directory");
            var (offset, stored, size, first, blocks) = mipEntries[level];
            if (
                offset < 80
                || stored <= 0
                || size <= 0
                || size > 128 << 20
                || blocks <= 0
                || first < 0
                || first > blockSizes.Length - blocks
            )
                throw new InvalidDataException("Invalid mip span");
            using var input = GetSourceStream();
            var bytes = new byte[size];
            using var output = new MemoryStream(bytes, true);
            long start = CommonHeader.EndOfHeader + offset;
            int used = 0;
            for (int i = 0; i < blocks; i++)
            {
                token.ThrowIfCancellationRequested();
                int span = blockSizes[first + i];
                if (span < 16 || span > stored - used)
                    throw new InvalidDataException("Invalid mip block");
                input.Position = start + used;
                ReadBlock(input, output);
                used += span;
            }
            if (output.Position != size)
                throw new InvalidDataException("Incomplete mip");
            return bytes;
        }

        private byte[] Read()
        {
            using var sourceStream = GetSourceStream();
            var offsets = GetBlockOffsets();

            byte[] data;
            using (var dataStream = new MemoryStream((int)CommonHeader.Length))
            {
                foreach (var offset in offsets)
                {
                    sourceStream.Position = ImageHeader.EndOfHeader + offset;
                    ReadBlock(sourceStream, dataStream);
                }
                data = dataStream.ToArray();
            }
            return data;
        }

        // The full-image and single-mip paths share this SqPack directory.
        private static (MipEntry[], ushort[]) ReadDirectory(byte[] header)
        {
            const int start = 24,
                stride = 20;
            if (header.Length < start)
                throw new InvalidDataException("Missing texture directory");
            int count = BitConverter.ToInt32(header, 20);
            if ((uint)count > (header.Length - start) / stride)
                throw new InvalidDataException("Truncated texture directory");
            var entries = new MipEntry[count];
            for (int i = 0; i < count; i++)
            {
                int offset = start + i * stride;
                entries[i] = new(
                    BitConverter.ToInt32(header, offset),
                    BitConverter.ToInt32(header, offset + 4),
                    BitConverter.ToInt32(header, offset + 8),
                    BitConverter.ToInt32(header, offset + 12),
                    BitConverter.ToInt32(header, offset + 16)
                );
            }
            int table = start + count * stride;
            var sizes = new ushort[(header.Length - table) / 2];
            for (int i = 0; i < sizes.Length; i++)
                sizes[i] = BitConverter.ToUInt16(header, table + i * 2);
            return (entries, sizes);
        }

        private IEnumerable<int> GetBlockOffsets()
        {
            int offset = 0;
            foreach (ushort size in blockSizes)
            {
                if (size == 0)
                    yield break;
                yield return offset;
                offset = checked(offset + size);
            }
        }

        #endregion
    }
}
