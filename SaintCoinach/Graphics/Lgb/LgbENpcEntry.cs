using System.Runtime.InteropServices;

namespace SaintCoinach.Graphics.Lgb
{
    public class LgbENpcEntry : ILgbEntry
    {
        #region Struct
        [StructLayout(LayoutKind.Sequential)]
        public struct HeaderData
        {
            #region Fields

            public LgbEntryType Type;
            public uint InstanceId;
            public int NameOffset;
            public Vector3 Translation;
            public Vector3 Rotation;
            public Vector3 Scale;
            public uint ENpcId;

            #endregion
            // 24 bytes of unknowns
        }
        #endregion

        #region Properties
        public LgbEntryType Type => Header.Type;
        public HeaderData Header { get; private set; }
        public string Name { get; private set; }
        #endregion

        #region Constructor
        public LgbENpcEntry(IO.PackCollection packs, byte[] buffer, int offset)
        {
            this.Header = buffer.ToStructure<HeaderData>(offset);
            this.Name = buffer.ReadString(offset + Header.NameOffset);
        }
        #endregion
    }
}
