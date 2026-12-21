using System.Runtime.InteropServices;

namespace SaintCoinach.Graphics;

[StructLayout(LayoutKind.Sequential, Pack = 1)]
public struct ShapeHeader
{
    #region Fields

    public uint NameOffset;
    public ushort StartLod0,
        StartLod1,
        StartLod2;
    public ushort CountLod0,
        CountLod1,
        CountLod2;

    #endregion
}
