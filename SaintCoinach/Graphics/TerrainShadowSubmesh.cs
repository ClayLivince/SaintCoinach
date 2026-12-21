using System.Runtime.InteropServices;

namespace SaintCoinach.Graphics;

[StructLayout(LayoutKind.Sequential, Pack = 1)]
public struct TerrainShadowSubmesh
{
    #region Fields

    public uint IndexOffset;
    public uint IndexCount;
    public ushort UnidentifiedAt08;
    public ushort UnidentifiedAt0A;

    #endregion
}
