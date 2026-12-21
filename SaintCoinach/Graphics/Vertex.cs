namespace SaintCoinach.Graphics
{
    public struct Vertex
    {
        #region Fields

        public Vector4? Position;
        public Vector4? BlendWeights;
        public uint? BlendIndices;
        public uint ExtraBlendIndices;
        public uint ExtraBlendWeights;
        public Vector3? Normal;

        // TEXCOORD0 packs the base UV in XY and optionally another pair in ZW.
        public Vector4? UV;
        public Vector4? TexCoord1;
        public Vector4? TexCoord2;
        public Vector4? Color1;
        public float? NormalW;

        // Some environment meshes declare a normalized byte vector at TEXCOORD5.
        public uint? PackedTexCoord5;
        public Vector4? Color;
        public Vector4? Tangent2;
        public Vector4? Tangent1;

        #endregion
    }
}
