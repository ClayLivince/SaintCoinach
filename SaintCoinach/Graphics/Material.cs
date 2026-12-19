using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace SaintCoinach.Graphics {
    [System.Diagnostics.DebuggerDisplay("{File.Path}")]
    public class Material {
        // TODO: One of the Unknowns most likely specifies what parts of /other/ models should be hidden
        //       Example: Gauntlets hiding rings or boots hiding the bottom of pants.
        private const string DummyTextureInMaterial = "dummy.tex";
        private const string DummyTexturePath = "common/graphics/texture/dummy.tex";

        #region Properties
        public MaterialDefinition Definition { get; private set; }
        public IO.File File { get; private set; }
        public ImcVariant Variant { get; private set; }

        public MaterialHeader Header { get; private set; }
        public Imaging.ImageFile[] TexturesFiles { get; private set; }
        public string[] TexturePaths { get; private set; }
        public uint ShaderFlags => (uint)MetadataHeader.Unknown1 | ((uint)MetadataHeader.Unknown2 << 16);
        public Imaging.ImageFile FindTexture(uint sampler) {
            foreach (var binding in TextureParameters)
                if (binding.ParameterId == sampler && (uint)binding.TextureIndex < TexturesFiles.Length)
                    return TexturesFiles[binding.TextureIndex];
            return null;
        }
        public string[] Maps { get; private set; }
        public string[] DataSets { get; private set; }
        public string Shader { get; private set; }
        public byte[] Unknown { get; private set; }
        public byte[] DataSetData { get; private set; }
        public MaterialMetadataHeader MetadataHeader { get; private set; }
        public Unknowns.MaterialStruct1[] UnknownStructs1 { get; private set; }
        public Unknowns.MaterialStruct2[] UnknownStructs2 { get; private set; }
        public MaterialTextureParameter[] TextureParameters { get; private set; }
        public byte[] Data { get; private set; }
        #endregion

        #region Constructor
        public Material(MaterialDefinition definition, IO.File file, ImcVariant variant) {
            this.Definition = definition;
            this.File = file;
            this.Variant = variant;

            Build();
        }
        #endregion

        #region Build
        private void Build() {
            var buffer = File.GetData();

            var offset = 0;

            if (buffer.Length < 16) throw new System.IO.InvalidDataException("Truncated MTRL header");
            this.Header = buffer.ToStructure<MaterialHeader>(ref offset);

            var stringsStart = offset + (4 * (Header.TextureCount + Header.MapCount + Header.DataSetCount));
            if (stringsStart + Header.StringsSize + Header.UnknownSize + Header.DataSetSize > buffer.Length - 12)
                throw new System.IO.InvalidDataException("Truncated MTRL data set");
            var texFileNames = TexturePaths = ReadStrings(buffer, ref offset, stringsStart, Header.TextureCount);
            var packs = File.Pack.Collection;

            this.TexturesFiles = new Imaging.ImageFile[Header.TextureCount];
            for (var i = 0; i < Header.TextureCount; ++i) {
                var path = texFileNames[i];
                if (path == DummyTextureInMaterial)
                    path = DummyTexturePath;
                var flags = BitConverter.ToUInt16(buffer, 18 + i * 4);
                var slash = path.LastIndexOf('/');
                if ((flags & 0x8000) != 0 && slash >= 0 && packs.TryGetFile(path.Insert(slash + 1, "--"), out var dx)
                    && dx is Imaging.ImageFile image)
                    TexturesFiles[i] = image;
                else if (slash >= 0 && packs.TryGetFile(path, out var texture))
                    TexturesFiles[i] = texture as Imaging.ImageFile;
            }

            this.Maps = ReadStrings(buffer, ref offset, stringsStart, Header.MapCount);
            this.DataSets = ReadStrings(buffer, ref offset, stringsStart, Header.DataSetCount);

            this.Shader = ReadName(buffer, stringsStart, Header.ShaderOffset);

            offset = stringsStart + Header.StringsSize;

            this.Unknown = new byte[Header.UnknownSize];
            Array.Copy(buffer, offset, this.Unknown, 0, Header.UnknownSize);
            offset += Header.UnknownSize;

            this.DataSetData = new byte[Header.DataSetSize];
            Array.Copy(buffer, offset, this.DataSetData, 0, Header.DataSetSize);
            offset += Header.DataSetSize;

            this.MetadataHeader = buffer.ToStructure<MaterialMetadataHeader>(ref offset);

            long end = offset + 8L * (MetadataHeader.UnknownStruct1Count + MetadataHeader.UnknownStruct2Count)
                + 12L * MetadataHeader.ParameterMappingCount + MetadataHeader.DataSize;
            if (end > buffer.Length) throw new System.IO.InvalidDataException("Truncated MTRL shader metadata");
            this.UnknownStructs1 = buffer.ToStructures<Unknowns.MaterialStruct1>(MetadataHeader.UnknownStruct1Count, ref offset);
            this.UnknownStructs2 = buffer.ToStructures<Unknowns.MaterialStruct2>(MetadataHeader.UnknownStruct2Count, ref offset);
            this.TextureParameters = buffer.ToStructures<MaterialTextureParameter>(MetadataHeader.ParameterMappingCount, ref offset);

            // The low byte selects the texture. The remaining bytes are padding.
            for (int i = 0; i < TextureParameters.Length; i++)
                TextureParameters[i].TextureIndex &= 255;
            if (MetadataHeader.DataSize > buffer.Length - offset)
                throw new System.IO.InvalidDataException("Truncated material parameters");
            this.Data = new byte[MetadataHeader.DataSize];
            Array.Copy(buffer, offset, this.Data, 0, MetadataHeader.DataSize);
        }
        private string ReadName(byte[] buffer, int start, int relative) {
            if (relative >= Header.StringsSize) throw new System.IO.InvalidDataException("Invalid material name offset");
            var bytes = buffer.AsSpan(start + relative, Header.StringsSize - relative);
            int length = bytes.IndexOf((byte)0);
            if (length < 0) throw new System.IO.InvalidDataException("Unterminated material name");
            return Encoding.UTF8.GetString(bytes[..length]);
        }
        private string[] ReadStrings(byte[] buffer, ref int offsetOffset, int stringsOffset, int count) {
            var values = new string[count];
            for (var i = 0; i < count; ++i) {
                var o = BitConverter.ToUInt16(buffer, offsetOffset);
                values[i] = ReadName(buffer, stringsOffset, o);
                offsetOffset += 4;
            }
            return values;
        }
        #endregion

        public unsafe System.Drawing.Image GetColorSet() {
            // ColorSet is R16G16B16A16F.
            if (DataSetData.Length < 512) throw new System.IO.InvalidDataException("No material color table");
            int width = DataSetData.Length >= 2048 ? 8 : 4;
            int height = width == 8 ? 32 : 16;

            var bmp = new System.Drawing.Bitmap(width, height);
            var i = 0;
            for (var y = 0; y < height; y++) {
                for (var x = 0; x < width; x++) {
                    var offset = i++ * 4 * 2;

                    var red = GetColorValue(HalfHelper.Unpack(DataSetData, offset));
                    var green = GetColorValue(HalfHelper.Unpack(DataSetData, offset + 2));
                    var blue = GetColorValue(HalfHelper.Unpack(DataSetData, offset + 4));
                    var alpha = GetColorValue(HalfHelper.Unpack(DataSetData, offset + 6));
                    bmp.SetPixel(x, y, System.Drawing.Color.FromArgb(alpha, red, green, blue));
                }
            }

            return bmp;
        }

        private static byte GetColorValue(float half) {
            if (half > 1)
                return byte.MaxValue;
            if (half < 0)
                return 0;
            return (byte)(half * byte.MaxValue);
        }
    }
}
