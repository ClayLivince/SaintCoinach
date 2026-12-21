using System;

namespace SaintCoinach.Graphics
{
    public class PapAnimation
    {
        #region Properties
        public PapFile Parent { get; private set; }
        public string Name { get; private set; }
        public short AnimationType { get; private set; }
        public bool IsFace { get; private set; }
        public int Index { get; private set; }
        public short UnidentifiedAt26 { get; private set; }
        #endregion

        #region Constructor
        internal PapAnimation(PapFile file, byte[] buffer, ref int offset)
        {
            Parent = file;
            var clip = PapFile.ReadClip(buffer, offset);
            Name = clip.Name;
            AnimationType = (short)clip.Type;
            Index = clip.Index;
            IsFace = clip.IsFace;
            if (file.Header.IsLegacy)
                offset += 24;
            else
            {
                UnidentifiedAt26 = BitConverter.ToInt16(buffer, offset + 38);
                offset += PapFile.ClipSize;
            }
        }
        #endregion
    }
}
