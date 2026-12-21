using System.Runtime.InteropServices;

namespace SaintCoinach.Graphics;

[StructLayout(LayoutKind.Sequential, Pack = 1)]
public struct MaterialShaderKey
{
    #region Fields

    public uint Category;
    public uint Value;

    #endregion
}
