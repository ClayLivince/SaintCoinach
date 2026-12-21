using System.Linq;

namespace SaintCoinach.Graphics
{
    [System.Diagnostics.DebuggerDisplay("{File.Path}")]
    public class Material
    {
        //       Example: Gauntlets hiding rings or boots hiding the bottom of pants.
        private const string DummyTextureInMaterial = "dummy.tex";
        private const string DummyTexturePath = "common/graphics/texture/dummy.tex";

        #region Properties
        public MaterialDefinition Definition { get; private set; }
        public IO.File File { get; private set; }
        public ImcVariant Variant { get; private set; }

        public MtrlFile Source { get; }
        public MaterialHeader Header => Source.Header;
        public Imaging.ImageFile[] TexturesFiles { get; private set; }
        public string[] TexturePaths { get; private set; }
        public uint ShaderFlags => MetadataHeader.ShaderFlags;

        public Imaging.ImageFile FindTexture(uint sampler)
        {
            foreach (var binding in TextureParameters)
                if (
                    binding.ParameterId == sampler
                    && (uint)binding.TextureIndex < TexturesFiles.Length
                )
                    return TexturesFiles[binding.TextureIndex];
            return null;
        }

        public string[] Maps { get; private set; }
        public string[] DataSets { get; private set; }
        public string Shader => Source.Shader;
        public byte[] AdditionalData => Source.AdditionalBytes;
        public byte[] DataSetData => Source.ColorBytes;
        public MaterialMetadataHeader MetadataHeader => Source.Metadata;
        public MaterialShaderKey[] ShaderKeys => Source.ShaderKeys;
        public MaterialConstant[] Constants => Source.Constants;
        public MaterialTextureParameter[] TextureParameters => Source.Samplers;
        public byte[] Data => Source.ShaderBytes;
        #endregion

        #region Constructor
        public Material(MaterialDefinition definition, IO.File file, ImcVariant variant)
        {
            this.Definition = definition;
            this.File = file;
            this.Variant = variant;

            Source = MtrlFile.Read(file.GetData());
            Build();
        }
        #endregion

        #region Build
        private void Build()
        {
            var source = Source;
            var texFileNames = TexturePaths = source.Textures.Select(t => t.Path).ToArray();
            var packs = File.Pack.Collection;

            this.TexturesFiles = new Imaging.ImageFile[Header.TextureCount];
            for (var i = 0; i < Header.TextureCount; ++i)
            {
                var path = texFileNames[i];
                if (path == DummyTextureInMaterial)
                    path = DummyTexturePath;
                var slash = path.LastIndexOf('/');
                if (
                    source.Textures[i].Dx11
                    && slash >= 0
                    && packs.TryGetFile(path.Insert(slash + 1, "--"), out var dx)
                    && dx is Imaging.ImageFile image
                )
                    TexturesFiles[i] = image;
                else if (slash >= 0 && packs.TryGetFile(path, out var texture))
                    TexturesFiles[i] = texture as Imaging.ImageFile;
            }

            Maps = source.UvSets.Select(set => set.Name).ToArray();
            DataSets = source.ColorSets.Select(set => set.Name).ToArray();
        }
        #endregion

        public unsafe System.Drawing.Image GetColorSet()
        {
            // ColorSet is R16G16B16A16F.
            if (DataSetData.Length < 512)
                throw new System.IO.InvalidDataException("No material color table");
            int width = DataSetData.Length >= 2048 ? 8 : 4;
            int height = width == 8 ? 32 : 16;

            var bmp = new System.Drawing.Bitmap(width, height);
            var i = 0;
            for (var y = 0; y < height; y++)
            {
                for (var x = 0; x < width; x++)
                {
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

        private static byte GetColorValue(float half)
        {
            if (half > 1)
                return byte.MaxValue;
            if (half < 0)
                return 0;
            return (byte)(half * byte.MaxValue);
        }
    }
}
