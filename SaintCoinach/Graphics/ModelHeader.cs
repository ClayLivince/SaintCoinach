using System.Runtime.InteropServices;

namespace SaintCoinach.Graphics;

[StructLayout(LayoutKind.Sequential, Pack = 1)]
public struct ModelHeader
{
    #region Fields

    public ushort MeshOffset;
    public ushort MeshCount;
    public float ModelLodRange;
    public float TextureLodRange;
    public ushort WaterOffset;
    public ushort WaterCount;
    public ushort ShadowOffset;
    public ushort ShadowCount;
    public ushort TerrainShadowOffset;
    public ushort TerrainShadowCount;
    public ushort VerticalFogOffset;
    public ushort VerticalFogCount;
    public uint EdgeGeometrySize;
    public uint EdgeGeometryDataOffset;
    public uint PolygonCount;
    public uint UnidentifiedAt28;
    public int VertexDataSize;
    public int IndexDataSize;
    public uint VertexDataOffset;
    public uint IndexDataOffset;

    #endregion
}
