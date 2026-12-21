using System.Runtime.InteropServices;

namespace SaintCoinach.Graphics;

[StructLayout(LayoutKind.Sequential, Pack = 1)]
public struct TerrainShadowMesh
{
    #region Fields

    public uint IndexCount;
    public uint StartIndex;
    public uint VertexBufferOffset;
    public ushort VertexCount;
    public ushort SubmeshIndex;
    public ushort SubmeshCount;
    public byte VertexBufferStride;
    private byte padding;

    #endregion
}
