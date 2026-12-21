using System.Runtime.InteropServices;

namespace SaintCoinach.Graphics;

[StructLayout(LayoutKind.Sequential, Pack = 1)]
public struct ShapeMeshHeader
{
    #region Fields

    public uint MeshStartIndex;
    public uint ValueCount;
    public uint ValueOffset;

    #endregion
}
