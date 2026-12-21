using System;
using System.Collections.Generic;

namespace SaintCoinach.Graphics
{
    public class ModelDefinition
    {
        public const int StringsCountOffset = 0x00;
        public const int StringsSizeOffset = 0x04;
        public const int StringsOffset = 0x08;

        public const int ModelCount = 3;

        #region Fields
        internal string[] MaterialNames;
        internal string[] AttributeNames;
        private Model[] _Models = new Model[ModelCount];
        #endregion

        #region Properties
        public IEnumerable<ModelQuality> AvailableQualities { get; private set; }
        public ModelDefinitionHeader Header { get; private set; }
        public ModelFile File { get; private set; }
        public VertexFormat[] VertexFormats { get; private set; }
        public ModelElement[] Elements { get; private set; }
        public ModelHeader[] ModelHeaders { get; private set; }
        public (ushort Offset, ushort Count)[] LightShafts { get; private set; }
        public MeshHeader[] MeshHeaders { get; private set; }
        public ModelAttribute[] Attributes { get; private set; }
        public TerrainShadowMesh[] TerrainShadowMeshes { get; private set; }
        public MeshPartHeader[] MeshPartHeaders { get; private set; }
        public TerrainShadowSubmesh[] TerrainShadowSubmeshes { get; private set; }
        public MaterialDefinition[] Materials { get; private set; }
        public string[] BoneNames { get; private set; }
        public BoneList[] BoneLists { get; private set; }
        public ShapeHeader[] ShapeHeaders { get; private set; }
        public ShapeMeshHeader[] ShapeMeshHeaders { get; private set; }
        public ShapeReplacement[] ShapeReplacements { get; private set; }
        public BoneIndices BoneIndices { get; private set; }

        // Here's padding, but not keeping a variable amount of 0s
        public ModelBoundingBoxes BoundingBoxes { get; private set; }
        public ExtraLod[] ExtraLods { get; private set; } = [];
        public ModelShape[] Shapes { get; private set; } = [];
        public NeckMorph[] NeckMorphs { get; private set; } = [];
        public FaceVertex[] FaceVertices { get; private set; } = [];
        public BoundingBox[] CullingGrid { get; private set; } = [];
        public Bone[] Bones { get; private set; }
        #endregion

        #region Constructor
        public ModelDefinition(ModelFile file)
        {
            File = file;

            Build();
        }
        #endregion

        #region Get
        public Model GetModel(int quality)
        {
            return GetModel((ModelQuality)quality);
        }

        public Model GetModel(ModelQuality quality)
        {
            var v = (int)quality;
            if (_Models[v] == null)
                _Models[v] = new Model(this, quality);
            return _Models[v];
        }
        #endregion

        #region Build
        private void Build()
        {
            const int DefinitionPart = 1;

            var buffer = File.GetPart(DefinitionPart);
            var stringsSize = BitConverter.ToInt32(buffer, StringsSizeOffset);

            var offset = StringsOffset + stringsSize; // Skipping those, they'll be read further along the road

            this.Header = buffer.ToStructure<ModelDefinitionHeader>(ref offset);
            this.Elements = buffer.ToStructures<ModelElement>(Header.ElementIdCount, ref offset);
            this.ModelHeaders = buffer.ToStructures<ModelHeader>(ModelCount, ref offset);

            // Extra LOD records are indicated by the second flags byte.
            LightShafts = new (ushort, ushort)[ModelCount];
            var data = new Inspection.AssetBuffer(buffer);
            if ((Header.Flags2 & 0x10) != 0)
            {
                ModelRange Range(int p) => new(data.ReadUInt16(p), data.ReadUInt16(p + 2));
                ExtraLods = data.Rows(
                    offset,
                    ModelCount,
                    40,
                    p => new ExtraLod(
                        Range(p),
                        Range(p + 4),
                        Range(p + 8),
                        Range(p + 12),
                        data.Rows(p + 16, 12, 2, data.ReadUInt16)
                    )
                );
                for (int i = 0; i < ModelCount; i++)
                    LightShafts[i] = (
                        ExtraLods[i].LightShaft.Offset,
                        ExtraLods[i].LightShaft.Count
                    );
                offset += 40 * ModelCount;
            }

            var availableQualities = new List<ModelQuality>();
            for (var i = 0; i < this.ModelHeaders.Length; ++i)
            {
                if (
                    ModelHeaders[i].MeshCount > 0
                    || ModelHeaders[i].WaterCount > 0
                    || ModelHeaders[i].VerticalFogCount > 0
                    || LightShafts[i].Count > 0
                )
                    availableQualities.Add((ModelQuality)i);
            }
            this.AvailableQualities = availableQualities;

            this.MeshHeaders = buffer.ToStructures<MeshHeader>(Header.MeshCount, ref offset);

            this.AttributeNames = ReadStrings(buffer, Header.AttributeCount, ref offset);
            this.Attributes = new ModelAttribute[Header.AttributeCount];
            for (var i = 0; i < Header.AttributeCount; ++i)
                this.Attributes[i] = new ModelAttribute(this, i);

            this.TerrainShadowMeshes = buffer.ToStructures<TerrainShadowMesh>(
                Header.TerrainShadowMeshCount,
                ref offset
            );
            this.MeshPartHeaders = buffer.ToStructures<MeshPartHeader>(
                Header.PartCount,
                ref offset
            );
            this.TerrainShadowSubmeshes = buffer.ToStructures<TerrainShadowSubmesh>(
                Header.TerrainShadowSubmeshCount,
                ref offset
            );

            this.MaterialNames = ReadStrings(buffer, Header.MaterialCount, ref offset);
            this.Materials = new MaterialDefinition[Header.MaterialCount];
            for (var i = 0; i < Header.MaterialCount; ++i)
                this.Materials[i] = new MaterialDefinition(this, i);

            this.BoneNames = ReadStrings(buffer, Header.BoneCount, ref offset);
            BoneLists =
                File.Version == 0x01000006
                    ? ReadBoneTables(
                        buffer,
                        Header.BoneTableCount,
                        Header.BoneTableArrayCount,
                        ref offset
                    )
                    : buffer.ToStructures<BoneList>(Header.BoneTableCount, ref offset);
            this.ShapeHeaders = buffer.ToStructures<ShapeHeader>(Header.ShapeCount, ref offset);
            this.ShapeMeshHeaders = buffer.ToStructures<ShapeMeshHeader>(
                Header.ShapeMeshCount,
                ref offset
            );
            this.ShapeReplacements = buffer.ToStructures<ShapeReplacement>(
                Header.ShapeValueCount,
                ref offset
            );
            Shapes = ModelShape.Read(this, buffer.AsMemory(StringsOffset, stringsSize));
            this.BoneIndices = new BoneIndices(buffer, ref offset);

            NeckMorphs = data.Rows(
                offset,
                Header.NeckMorphCount,
                32,
                p => new NeckMorph(
                    data.ReadVector3(p),
                    data.ReadUInt32(p + 12),
                    data.ReadVector3(p + 16),
                    data.ReadUInt32(p + 28)
                )
            );
            offset += NeckMorphs.Length * 32;
            FaceVertices = data.Rows(
                offset,
                Header.FaceVertexCount,
                16,
                p => new FaceVertex(data.ReadVector3(p), data.ReadUInt32(p + 12))
            );
            offset += FaceVertices.Length * 16;
            data.Check(
                offset,
                1 + data.ReadByte(offset) + 128 + 32 * (Header.BoneCount + Header.CullingGridCount)
            );
            offset += buffer[offset] + 1; // Just padding, first byte specifying how many 0-bytes follow.

            this.BoundingBoxes = buffer.ToStructure<ModelBoundingBoxes>(ref offset);

            this.Bones = new Bone[Header.BoneCount];
            for (var i = 0; i < Header.BoneCount; ++i)
                this.Bones[i] = new Bone(this, i, buffer, ref offset);

            CullingGrid = buffer.ToStructures<BoundingBox>(Header.CullingGridCount, ref offset);

            BuildVertexFormats();
        }

        // MDL v6 uses offsets measured in four-byte units from each table descriptor.
        private static BoneList[] ReadBoneTables(
            byte[] data,
            int count,
            int arrayCount,
            ref int offset
        )
        {
            int start = offset;
            int end = checked(start + count * 4);
            if (end > data.Length)
                throw new System.IO.InvalidDataException("Truncated MDL bone table directory.");
            var tables = new BoneList[count];
            for (int i = 0; i < count; i++)
            {
                int descriptor = start + i * 4;
                int pos = descriptor + BitConverter.ToUInt16(data, descriptor) * 4;
                int length = BitConverter.ToUInt16(data, descriptor + 2);
                if (pos < start + count * 4 || pos > data.Length - length * 2)
                    throw new System.IO.InvalidDataException("Invalid MDL bone table extent.");
                var bones = new ushort[length];
                Buffer.BlockCopy(data, pos, bones, 0, length * 2);
                tables[i] = new BoneList { ActualCount = (uint)length, Bones = bones };
                end = Math.Max(end, pos + ((length + 1) & ~1) * 2);
            }
            int declared = checked(start + count * 4 + arrayCount * 2);
            if (declared < end || declared > data.Length)
                throw new System.IO.InvalidDataException("Invalid MDL bone table storage");
            offset = declared;
            return tables;
        }

        private void BuildVertexFormats()
        {
            const int FormatPart = 0;

            var buffer = File.GetPart(FormatPart);

            this.VertexFormats = new VertexFormat[Header.MeshCount];
            var offset = 0;
            for (var i = 0; i < Header.MeshCount; ++i)
                this.VertexFormats[i] = new VertexFormat(buffer, ref offset);
        }

        private static string[] ReadStrings(byte[] buffer, int count, ref int offset)
        {
            var values = new string[count];
            for (var i = 0; i < count; ++i)
            {
                var stringOffset = BitConverter.ToInt32(buffer, offset);
                values[i] = buffer.ReadString(StringsOffset + stringOffset);
                offset += 4;
            }
            return values;
        }
        #endregion
    }
}
