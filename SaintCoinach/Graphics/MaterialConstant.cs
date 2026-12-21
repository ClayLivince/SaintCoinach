using System.Runtime.InteropServices;

namespace SaintCoinach.Graphics;

[StructLayout(LayoutKind.Sequential, Pack = 1)]
public struct MaterialConstant
{
    #region Fields

    public uint Id;

    // Byte range relative to the material shader data, not the file header.
    public ushort Offset;
    public ushort Size;

    #endregion
}
