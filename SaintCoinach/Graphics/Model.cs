using System.Collections.Generic;
using System.Linq;

namespace SaintCoinach.Graphics
{
    public class Model
    {
        #region Properties
        public ModelDefinition Definition { get; private set; }
        public ModelQuality Quality { get; private set; }
        public ModelHeader Header
        {
            get { return Definition.ModelHeaders[(int)Quality]; }
        }
        public Mesh[] Meshes { get; private set; }
        #endregion

        #region Constructor
        public Model(ModelDefinition definition, ModelQuality quality)
        {
            Definition = definition;
            Quality = quality;

            Build();
        }
        #endregion

        #region Build
        private void Build()
        {
            const int VertexPartOffset = 2;
            const int IndexPartOffset = 8;

            var vertexBuffer = Definition.File.GetPart(VertexPartOffset + (int)Quality);
            var indexBuffer = Definition.File.GetPart(IndexPartOffset + (int)Quality);

            // LOD ranges may overlap. Shadow-only geometry is not a color pass.
            var shafts = Definition.LightShafts[(int)Quality];
            var indices = new SortedSet<int>();
            void Include(int first, int count)
            {
                if (count == 0)
                    return;
                if (first > Definition.MeshHeaders.Length - count)
                    throw new System.IO.InvalidDataException("Invalid MDL mesh range");
                for (int i = 0; i < count; i++)
                    indices.Add(first + i);
            }
            Include(Header.MeshOffset, Header.MeshCount);
            Include(Header.WaterOffset, Header.WaterCount);
            Include(Header.VerticalFogOffset, Header.VerticalFogCount);
            Include(shafts.Offset, shafts.Count);
            Meshes = indices.Select(i => new Mesh(this, i, vertexBuffer, indexBuffer)).ToArray();
        }
        #endregion
    }
}
