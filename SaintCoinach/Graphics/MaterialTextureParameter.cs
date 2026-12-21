using System.Runtime.InteropServices;

namespace SaintCoinach.Graphics
{
    public enum TextureAddressMode
    {
        Repeat,
        MirroredRepeat,
        ClampToEdge,
        ClampToBorder,
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct MaterialTextureParameter
    {
        #region Fields

        public uint ParameterId;
        public uint Flags;
        public int TextureIndex;

        #endregion
        #region Properties

        public readonly int? BoundTexture => TextureIndex == 255 ? null : TextureIndex;
        public readonly TextureAddressMode AddressU => (TextureAddressMode)(Flags & 3);
        public readonly TextureAddressMode AddressV => (TextureAddressMode)((Flags >> 2) & 3);
        public readonly TextureAddressMode AddressW => (TextureAddressMode)((Flags >> 4) & 3);
        public readonly float LodBias => ((int)(Flags << 12) >> 22) / 32f;
        public readonly bool Anisotropic => ((Flags >> 6) & 15) == 13;

        #endregion
    }
}
