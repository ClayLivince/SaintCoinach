using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using BCnEncoder.Decoder;
using BCnEncoder.Shared;
using DotSquish;

namespace SaintCoinach.Imaging
{
    struct DDS_PIXELFORMAT
    {
        #region Fields

        public uint dwSize;
        public uint dwFlags;
        public uint dwFourCC;
        public uint dwRGBBitCount;
        public uint dwRBitMask;
        public uint dwGBitMask;
        public uint dwBBitMask;
        public uint dwABitMask;

        #endregion
    };

    struct DDS_HEADER
    {
        #region Fields

        public uint dwSize;
        public uint dwFlags;
        public uint dwHeight;
        public uint dwWidth;
        public uint dwPitchOrLinearSize;
        public uint dwDepth;
        public uint dwMipMapCount;
        public uint dwReserved0;
        public uint dwReserved1;
        public uint dwReserved2;
        public uint dwReserved3;
        public uint dwReserved4;
        public uint dwReserved5;
        public uint dwReserved6;
        public uint dwReserved7;
        public uint dwReserved8;
        public uint dwReserved19;
        public uint dwReserved10;

        public DDS_PIXELFORMAT ddspf;
        public uint dwCaps;
        public uint dwCaps2;
        public uint dwCaps3;
        public uint dwCaps4;
        public uint dwReserved11;

        #endregion
    };

    enum DDSD_ENUM : uint
    {
        DDSD_CAPS = 0x1, //Required in every.dds file.
        DDSD_HEIGHT = 0x2, //Required in every.dds file.
        DDSD_WIDTH = 0x4, //Required in every.dds file.
        DDSD_PITCH = 0x8, //Required when pitch is provided for an uncompressed texture.
        DDSD_PIXELFORMAT = 0x1000, //Required in every.dds file.
        DDSD_MIPMAPCOUNT = 0x20000, //Required in a mipmapped texture.
        DDSD_LINEARSIZE = 0x80000, //Required when pitch is provided for a compressed texture.
        DDSD_DEPTH = 0x800000, //Required in a depth texture
    }

    enum DDPF_ENUM : uint
    {
        DDPF_ALPHAPIXELS = 0x1, // Texture contains alpha data; dwRGBAlphaBitMask contains valid data.
        DDPF_ALPHA = 0x2, // Used in some older DDS files for alpha channel only uncompressed data (dwRGBBitCount contains the alpha channel bitcount; dwABitMask contains valid data)
        DDPF_FOURCC = 0x4, // Texture contains compressed RGB data; dwFourCC contains valid data.
        DDPF_RGB = 0x40, // Texture contains uncompressed RGB data; dwRGBBitCountand the RGB masks(dwRBitMask, dwGBitMask, dwBBitMask) contain valid data.
    }

    /// <summary>
    ///     Helper class for converting image files as stored in SqPack
    ///     to formats useable in .NET
    /// </summary>
    public class ImageConverter
    {
        /// <summary>
        ///     Method signature for processing data as stored in SqPack into ARGB.
        /// </summary>
        /// <param name="src">Source buffer.</param>
        /// <param name="dst">_Buffer to write into.</param>
        /// <param name="width">Width of the image.</param>
        /// <param name="height">Height of the image.</param>
        private delegate void Preprocessor(byte[] src, byte[] dst, int width, int height);

        private static readonly Dictionary<ImageFormat, Preprocessor> Preprocessors =
            new Dictionary<ImageFormat, Preprocessor>
            {
                { ImageFormat.A1R5G5B5, ProcessA1R5G5B5 },
                { ImageFormat.A4R4G4B4, ProcessA4R4G4B4 },
                { ImageFormat.A8, ProcessA8 },
                { ImageFormat.A8R8G8B8_2, ProcessA8R8G8B8 },
                { ImageFormat.A8R8G8B8_5, ProcessA8R8G8B8 },
                { ImageFormat.Dxt1, ProcessDxt1 },
                { ImageFormat.Dxt3, ProcessDxt3 },
                { ImageFormat.Dxt5, ProcessDxt5 },
                { ImageFormat.BC4, ProcessBC4 },
                { ImageFormat.BC5, ProcessBC5 },
                { ImageFormat.BC7, ProcessBC7 },
            };

        #region Convert

        public static Image Convert(ImageFile file)
        {
            return Convert(file.GetData(), file.Format, file.Width, file.Height);
        }

        public static unsafe Image Convert(byte[] src, ImageFormat format, int width, int height)
        {
            var argb = GetA8R8G8B8(src, format, width, height);

            Image image;
            fixed (byte* p = argb)
            {
                var ptr = (IntPtr)p;
                using var tempImage = new Bitmap(
                    width,
                    height,
                    width * 4,
                    PixelFormat.Format32bppArgb,
                    ptr
                );
                image = new Bitmap(tempImage);
            }
            return image;
        }

        public static byte[] GetA8R8G8B8(ImageFile file)
        {
            return GetA8R8G8B8(file.GetData(), file.Format, file.Width, file.Height);
        }

        static byte[] Channels(byte[] source, ImageFormat format, int pixels)
        {
            int channels = ((int)format >> 8) & 15;
            int bytes = (1 << (((int)format >> 4) & 15)) / (8 * channels);
            if ((long)pixels * channels * bytes > source.Length)
                throw new System.IO.InvalidDataException("Truncated TEX channels");
            bool floating = ((int)format >> 12) == 2;
            byte Channel(int index)
            {
                int p = index * bytes;
                if (!floating)
                    return source[p + bytes - 1];
                float value =
                    bytes == 2
                        ? (float)BitConverter.ToHalf(source, p)
                        : BitConverter.ToSingle(source, p);
                return float.IsNaN(value)
                    ? (byte)0
                    : (byte)MathF.Round(Math.Clamp(value, 0, 1) * 255);
            }
            byte[] result = new byte[pixels * 4];
            for (int j = 0; j < pixels; j++)
            {
                int q = j * channels;
                byte red = Channel(q);
                result[j * 4] =
                    channels == 4 ? Channel(q + 2)
                    : channels == 1 ? red
                    : (byte)0;
                result[j * 4 + 1] = channels > 1 ? Channel(q + 1) : red;
                result[j * 4 + 2] = red;
                result[j * 4 + 3] = channels == 4 ? Channel(q + 3) : (byte)255;
            }
            return result;
        }

        public static byte[] GetA8R8G8B8(byte[] src, ImageFormat format, int width, int height)
        {
            if (width <= 0 || height <= 0 || (long)width * height > int.MaxValue / 4)
                throw new System.IO.InvalidDataException("Invalid image dimensions");
            if (
                format
                is ImageFormat.R16Float
                    or ImageFormat.R32Float
                    or ImageFormat.R16G16F
                    or ImageFormat.Rg32Float
                    or ImageFormat.A16R16G16B16Float
                    or ImageFormat.A32R32G32B32Float
                    or ImageFormat.R16Unorm
                    or ImageFormat.Rg16Unorm
                    or ImageFormat.R8Unorm
                    or ImageFormat.Rg8Unorm
                    or ImageFormat.R8Uint
                    or ImageFormat.R16Uint
                    or ImageFormat.R32Uint
                    or ImageFormat.L8
                    or ImageFormat.D16
                    or ImageFormat.Shadow16
            )
                return Channels(src, format, width * height);
            if (format == ImageFormat.A8R8G8B8_Cube)
            {
                var opaque = new byte[width * height * 4];
                ProcessA8R8G8B8(src, opaque, width, height);
                for (int j = 3; j < opaque.Length; j += 4)
                    opaque[j] = 255;
                return opaque;
            }
            if (!Preprocessors.TryGetValue(format, out var proc))
                throw new NotSupportedException(
                    string.Format("Unsupported image format {0}", format)
                );

            var argb = new byte[width * height * 4];
            proc(src, argb, width, height);
            return argb;
        }

        /// <summary>
        /// Attempt to convert ImageFile to DDS file. Returns null if no DXT1/3/5 texture found.
        /// </summary>
        public static byte[] GetDDS(ImageFile file)
        {
            var bytes2 = file.GetData();
            //var offset = bytes2[file.ImageHeader.EndOfHeader];
            var width = file.ImageHeader.Width;
            var height = file.ImageHeader.Height;

            DDS_HEADER header = new DDS_HEADER();
            DDS_PIXELFORMAT format = header.ddspf;

            format.dwFlags = (uint)(DDPF_ENUM.DDPF_ALPHAPIXELS | DDPF_ENUM.DDPF_FOURCC);
            header.dwFlags |= (uint)(
                DDSD_ENUM.DDSD_CAPS
                | DDSD_ENUM.DDSD_HEIGHT
                | DDSD_ENUM.DDSD_WIDTH
                | DDSD_ENUM.DDSD_PIXELFORMAT
                | DDSD_ENUM.DDSD_LINEARSIZE
            );
            header.dwFlags |= (uint)DDSD_ENUM.DDSD_MIPMAPCOUNT;

            switch (file.ImageHeader.Format)
            {
                case ImageFormat.Dxt1:
                    format.dwFourCC = 0x31545844;
                    header.dwPitchOrLinearSize = (uint)(
                        Math.Max((uint)1, ((width + 3) / 4))
                        * Math.Max((uint)1, ((height + 3) / 4))
                        * 8
                    );
                    break;
                case ImageFormat.Dxt3:
                    format.dwFourCC = 0x33545844;
                    header.dwPitchOrLinearSize = (uint)(
                        Math.Max((uint)1, ((width + 3) / 4))
                        * Math.Max((uint)1, ((height + 3) / 4))
                        * 16
                    );
                    break;
                case ImageFormat.Dxt5:
                    format.dwFourCC = 0x35545844;
                    header.dwPitchOrLinearSize = (uint)(
                        Math.Max((uint)1, ((width + 3) / 4))
                        * Math.Max((uint)1, ((height + 3) / 4))
                        * 16
                    );
                    break;
                /*
                case ImageFormat.A8R8G8B8_1:
                case ImageFormat.A8R8G8B8_2:
                case ImageFormat.A8R8G8B8_4:
                case ImageFormat.A8R8G8B8_5:
                    format.dwFlags = (uint)(DDPF_ENUM.DDPF_ALPHA | DDPF_ENUM.DDPF_RGB);
                    format.dwFourCC = 0x42475241;
                    header.dwPitchOrLinearSize = (uint)(width * height);
                    header.dwFlags &= ~(uint)DDSD_ENUM.DDSD_LINEARSIZE;
                    header.dwFlags |= (uint)DDSD_ENUM.DDSD_PITCH;
                    break;
                */
                default:
                    System.Diagnostics.Debug.WriteLine(
                        "Texture format "
                            + file.ImageHeader.Format.ToString()
                            + " DDS export not supported!\n"
                    );
                    return null;
                    break;
            }

            format.dwSize = 32;

            header.dwSize = 124; // why set this if it MUST be 124?
            header.dwHeight = (uint)height;
            header.dwWidth = (uint)width;
            header.dwMipMapCount = (byte)file.ImageHeader.MipCount;
            header.dwCaps = 0x08 | 0x400000 | 0x1000; // DDSCAPS_COMPLEX | DDSCAPS_MIPMAP | DDSCAPS_TEXTURE

            header.ddspf = format;

            List<byte> data = new List<byte>();

            int size = System.Runtime.InteropServices.Marshal.SizeOf<DDS_HEADER>();
            byte[] headerBytes = new byte[size];

            var ptr = System.Runtime.InteropServices.Marshal.AllocHGlobal(size);
            System.Runtime.InteropServices.Marshal.StructureToPtr(header, ptr, false);
            System.Runtime.InteropServices.Marshal.Copy(ptr, headerBytes, 0, size);
            System.Runtime.InteropServices.Marshal.FreeHGlobal(ptr);

            data.AddRange(System.Text.ASCIIEncoding.UTF8.GetBytes("DDS "));
            data.AddRange(headerBytes);
            data.AddRange(bytes2);

            return data.ToArray();
        }

        #endregion

        #region Preprocessors


        private static void ProcessA1R5G5B5(byte[] src, byte[] dst, int width, int height)
        {
            for (var i = 0; (i + 2) <= 2 * width * height; i += 2)
            {
                var v = BitConverter.ToUInt16(src, i);

                var a = (uint)(v & 0x8000);
                var r = (uint)(v & 0x7C00);
                var g = (uint)(v & 0x03E0);
                var b = (uint)(v & 0x001F);

                var rgb = ((r << 9) | (g << 6) | (b << 3));
                var argbValue = (a * 0x1FE00 | rgb | ((rgb >> 5) & 0x070707));

                for (var j = 0; j < 4; ++j)
                    dst[i * 2 + j] = (byte)(argbValue >> (8 * j));
            }
        }

        private static void ProcessA4R4G4B4(byte[] src, byte[] dst, int width, int height)
        {
            for (var i = 0; (i + 2) <= 2 * width * height; i += 2)
            {
                var v = BitConverter.ToUInt16(src, i);

                for (var j = 0; j < 4; ++j)
                    dst[i * 2 + j] = (byte)(((v >> (4 * j)) & 0x0F) << 4);
            }
        }

        // 0x1131 is an 8-bit coverage mask. Trailing bytes are lower mip
        // levels, not additional color channels of the top-level image.
        private static void ProcessA8(byte[] src, byte[] dst, int width, int height)
        {
            if (src.Length < dst.Length / 4)
                throw new System.IO.InvalidDataException("Short A8 texture");
            for (int i = 0; i < dst.Length / 4; i++)
            {
                dst[4 * i] = dst[4 * i + 1] = dst[4 * i + 2] = 255;
                dst[4 * i + 3] = src[i];
            }
        }

        private static void ProcessA8R8G8B8(byte[] src, byte[] dst, int width, int height)
        {
            // Some transparent images have larger dst lengths than their src.
            var length = Math.Min(src.Length, dst.Length);
            Array.Copy(src, dst, length);
        }

        private static void ProcessDxt1(byte[] src, byte[] dst, int width, int height)
        {
            var dec = Squish.DecompressImage(src, width, height, SquishOptions.DXT1);
            Array.Copy(dec, dst, dst.Length);
        }

        private static void ProcessDxt3(byte[] src, byte[] dst, int width, int height)
        {
            var dec = Squish.DecompressImage(src, width, height, SquishOptions.DXT3);
            Array.Copy(dec, dst, dst.Length);
        }

        private static void ProcessDxt5(byte[] src, byte[] dst, int width, int height)
        {
            var dec = Squish.DecompressImage(src, width, height, SquishOptions.DXT5);
            Array.Copy(dec, dst, dst.Length);
        }

        // https://github.com/0ceal0t/Dalamud-VFXEditor/blob/main/VFXEditor/Formats/TextureFormat/TextureDataFile.cs#L275

        private static void ProcessBC4(byte[] src, byte[] dst, int width, int height)
        {
            ProcessBC(src, dst, width, height, CompressionFormat.Bc4);
            for (int i = 0; i < dst.Length; i += 4)
            {
                dst[i] = dst[i + 1] = dst[i + 2];
                dst[i + 3] = 255;
            }
        }

        private static void ProcessBC5(byte[] src, byte[] dst, int width, int height)
        {
            ProcessBC(src, dst, width, height, CompressionFormat.Bc5);
        }

        private static void ProcessBC7(byte[] src, byte[] dst, int width, int height)
        {
            ProcessBC(src, dst, width, height, CompressionFormat.Bc7);
        }

        private static void ProcessBC(
            byte[] src,
            byte[] dst,
            int width,
            int height,
            CompressionFormat format
        )
        {
            var decoder = new BcDecoder();
            var output = decoder.DecodeRaw2D(src, width, height, format).ToArray();

            var p = 0;
            for (var i = 0; i < height; i++)
            {
                for (var j = 0; j < width; j++)
                {
                    var pixel = output[i, j];
                    dst[p] = pixel.b;
                    dst[p + 1] = pixel.g;
                    dst[p + 2] = pixel.r;
                    dst[p + 3] = pixel.a;
                    p += 4;
                }
            }
        }
        #endregion
    }
}
