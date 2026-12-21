using System.Runtime.InteropServices;

namespace SaintCoinach.Graphics;

[StructLayout(LayoutKind.Sequential, Pack = 1)]
public struct ShapeReplacement
{
    #region Fields

    public ushort Index;
    public ushort Vertex;

    #endregion
}
