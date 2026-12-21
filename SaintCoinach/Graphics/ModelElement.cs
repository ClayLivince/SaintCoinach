using System.Runtime.InteropServices;

namespace SaintCoinach.Graphics;

[StructLayout(LayoutKind.Sequential, Pack = 1)]
public struct ModelElement
{
    #region Fields

    public uint ElementId;
    public uint ParentBoneNameOffset;
    public Vector3 Translation;
    public Vector3 Rotation;

    #endregion
}
