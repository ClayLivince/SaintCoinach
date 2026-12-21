namespace SaintCoinach.Graphics
{
    [System.Diagnostics.DebuggerDisplay(
        "{Name} ( {BoundsMin.X}, {BoundsMin.Y}, {BoundsMin.Z}, {BoundsMin.W} ) -> ( {BoundsMax.X}, {BoundsMax.Y}, {BoundsMax.Z}, {BoundsMax.W} )"
    )]
    public class Bone
    {
        #region Properties
        public ModelDefinition Definition { get; private set; }
        public string Name { get; private set; }
        public int Index { get; private set; }
        public Vector4 BoundsMin { get; private set; }
        public Vector4 BoundsMax { get; private set; }
        #endregion

        #region Constructor
        internal Bone(ModelDefinition definition, int index, byte[] buffer, ref int offset)
        {
            this.Definition = definition;
            this.Index = index;
            this.Name = definition.BoneNames[index];

            this.BoundsMin = buffer.ToStructure<Vector4>(ref offset);
            this.BoundsMax = buffer.ToStructure<Vector4>(ref offset);
        }
        #endregion
    }
}
