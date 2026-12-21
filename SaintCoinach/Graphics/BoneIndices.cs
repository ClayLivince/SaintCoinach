using System;

namespace SaintCoinach.Graphics
{
    public struct BoneIndices
    { // 8 in hsl, provides references to bones for MeshPartHeader
        #region Fields

        public readonly int DataSize;
        public readonly ushort[] Bones;

        #endregion

        #region Properties

        public int Size
        {
            get { return DataSize + 4; }
        }

        #endregion

        public BoneIndices(byte[] buffer, ref int offset)
        {
            DataSize = BitConverter.ToInt32(buffer, offset);
            offset += 4;
            if (DataSize < 0 || DataSize > buffer.Length - offset || (DataSize & 1) != 0)
                throw new System.IO.InvalidDataException("Invalid MDL bone index size.");
            Bones = new ushort[DataSize / 2];
            for (var i = 0; i < Bones.Length; ++i)
            {
                Bones[i] = BitConverter.ToUInt16(buffer, offset);
                offset += 2;
            }
        }
    }
}
