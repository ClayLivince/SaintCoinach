using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace SaintCoinach.Graphics {
    public class PapAnimation {
        #region Properties
        public PapFile Parent { get; private set; }
        public string Name { get; private set; }
        public short Unknown20 { get; private set; }
        public bool IsFace { get; private set; }
        public int Index { get; private set; }
        public short Unknown26 { get; private set; }
        #endregion

        #region Constructor
        internal PapAnimation(PapFile file, byte[] buffer, ref int offset) {
            Parent = file;
            var clip = PapFile.ReadClip(buffer, offset);
            Name = clip.Name;
            Unknown20 = (short)clip.Type;
            Index = clip.Index;
            IsFace = clip.IsFace;
            Unknown26 = BitConverter.ToInt16(buffer, offset + 38);
            offset += PapFile.ClipSize;
        }
        #endregion
    }
}
