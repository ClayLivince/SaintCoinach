using System.Runtime.InteropServices;

namespace SaintCoinach.Graphics
{
    [StructLayout(LayoutKind.Sequential)]
    public struct ImcVariant
    {
        #region Fields

        public byte MaterialId;
        public byte DecalId;
        public ushort PartVisibilityMask;
        public byte VfxId;
        public byte MaterialAnimationFlags;

        #endregion

        #region Properties

        public readonly ushort AttributeMask => (ushort)(PartVisibilityMask & 1023);
        public readonly byte SoundId => (byte)(PartVisibilityMask >> 10);
        public readonly byte MaterialAnimationId => (byte)(MaterialAnimationFlags & 15);

        #endregion

        public static readonly ImcVariant Default = new ImcVariant
        {
            MaterialId = 1,
            PartVisibilityMask = 0x03FF,
            VfxId = 0x00,
            MaterialAnimationFlags = 0x00,
        };

        public static implicit operator ModelVariantIdentifier(ImcVariant imcVariant)
        {
            return new ModelVariantIdentifier { ImcVariant = imcVariant };
        }
    }
}
