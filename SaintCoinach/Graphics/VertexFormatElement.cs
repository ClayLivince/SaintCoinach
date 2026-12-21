using System.Runtime.InteropServices;

namespace SaintCoinach.Graphics;

[StructLayout(LayoutKind.Sequential, Pack = 1)]
public struct VertexFormatElement
{
    #region Fields

    // Source stream index. 0xFF terminates the declaration.
    public byte SourcePart;
    public byte Offset;
    public VertexDataType DataType;
    public VertexAttribute Attribute;

    // Distinguishes attributes of the same kind, such as two UV sets.
    public byte UsageIndex;
    private byte padding05;
    private byte padding06;
    private byte padding07;

    #endregion
}
