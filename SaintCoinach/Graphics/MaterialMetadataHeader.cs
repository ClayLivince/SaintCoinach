using System.Runtime.InteropServices;

namespace SaintCoinach.Graphics;

[StructLayout(LayoutKind.Sequential, Pack = 1)]
public struct MaterialMetadataHeader
{
    #region Fields

    public ushort DataSize;
    public ushort ShaderKeyCount;
    public ushort ConstantCount;
    public ushort ParameterMappingCount;
    public uint ShaderFlags;

    #endregion
}
