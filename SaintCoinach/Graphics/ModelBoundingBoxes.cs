using System.Runtime.InteropServices;

namespace SaintCoinach.Graphics
{
    [StructLayout(LayoutKind.Sequential)]
    public struct ModelBoundingBoxes
    {
        #region Fields

        public BoundingBox Bounds;
        public BoundingBox Model;
        public BoundingBox Water;
        public BoundingBox VerticalFog;

        #endregion
    }
}
