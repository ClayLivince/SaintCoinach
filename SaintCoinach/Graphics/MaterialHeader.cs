using System.Runtime.InteropServices;

namespace SaintCoinach.Graphics;

[StructLayout(LayoutKind.Sequential, Pack = 1)]
public struct MaterialHeader
{
    #region Fields

    public uint Version;
    public ushort FileSize;
    public ushort DataSetSize;
    public ushort StringsSize;
    public ushort ShaderOffset;
    public byte TextureCount;
    public byte UvSetCount;
    public byte ColorSetCount;
    public byte AdditionalDataSize;

    #endregion

    #region Properties
    internal readonly int AdditionalDataOffset =>
        16 + 4 * (TextureCount + UvSetCount + ColorSetCount) + StringsSize;
    #endregion
}
