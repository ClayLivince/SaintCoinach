using System.Runtime.InteropServices;

namespace SaintCoinach.Graphics;

[StructLayout(LayoutKind.Sequential, Pack = 1)]
public struct ModelDefinitionHeader
{
    #region Fields

    // MDL model header, 0x38 bytes. All counts follow the order of the on-disk tables.
    public float Radius;
    public ushort MeshCount;
    public ushort AttributeCount;
    public ushort PartCount;
    public ushort MaterialCount;
    public ushort BoneCount;
    public ushort BoneTableCount;
    public ushort ShapeCount;
    public ushort ShapeMeshCount;
    public ushort ShapeValueCount;
    public byte LodCount;
    public byte Flags1;
    public ushort ElementIdCount;
    public byte TerrainShadowMeshCount;
    public byte Flags2;
    public float ModelClipDistance;
    public float ShadowClipDistance;
    public ushort CullingGridCount;
    public ushort TerrainShadowSubmeshCount;
    public byte Flags3;
    public byte MaterialChangeIndex;
    public byte CrestChangeIndex;
    public byte NeckMorphCount;
    public ushort BoneTableArrayCount;
    public ushort UnidentifiedAt2E;
    public ushort FaceVertexCount;
    private ushort padding32;
    private ushort padding34;
    private ushort padding36;

    #endregion

    #region Properties

    // The file stores disable flags, while callers ask about enabled features.
    public readonly bool Waving => (Flags1 & 0x04) == 0;
    public readonly bool CastsShadow => (Flags1 & 0x01) == 0;

    #endregion
}
