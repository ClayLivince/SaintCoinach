using System.Runtime.InteropServices;

namespace SaintCoinach.Graphics.Lgb
{
    public class LgbEventObjectEntry : ILgbEntry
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
            public uint EventObjectId;
            public uint GimmickId;

            #endregion
            // + unknowns
        }
        #endregion

        #region Properties
        LgbEntryType ILgbEntry.Type
        {
            get { return Header.Type; }
        }
        public HeaderData Header { get; private set; }
        public string Name { get; private set; }
        public Sgb.SgbFile Gimmick { get; private set; }
        #endregion

        #region Constructor
        public LgbEventObjectEntry(IO.PackCollection packs, byte[] buffer, int offset)
        {
            this.Header = buffer.ToStructure<HeaderData>(offset);
            this.Name = buffer.ReadString(offset + Header.NameOffset);
        }
        #endregion
    }
}
