using System;
using System.Runtime.InteropServices;

namespace SaintCoinach.Graphics.Sgb
{
    public class SgbGimmickEntry : ISgbGroupEntry
    {
        #region Struct
        [StructLayout(LayoutKind.Sequential)]
        public struct HeaderData
        {
            #region Fields

            public SgbGroupEntryType Type;
            public uint GimmickId;
            public int NameOffset;
            public Vector3 Translation;
            public Vector3 Rotation;
            public Vector3 Scale;
            public int GimmickFileOffset;
            public Inspection.DoorState InitialDoorState;

            #endregion
            // SgbGimmickEntry size is around 152 bytes?
        }
        #endregion

        #region Properties
        SgbGroupEntryType ISgbGroupEntry.Type
        {
            get { return Header.Type; }
        }
        public HeaderData Header { get; private set; }
        public string Name { get; private set; }
        readonly Lazy<SgbFile> child;
        public SgbFile Gimmick => child.Value;
        #endregion

        #region Constructor
        public SgbGimmickEntry(IO.PackCollection packs, byte[] buffer, int offset)
        {
            this.Header = buffer.ToStructure<HeaderData>(offset);
            this.Name = buffer.ReadString(offset + Header.NameOffset);

            var sgbFileName = buffer.ReadString(offset + Header.GimmickFileOffset);
            child = new Lazy<SgbFile>(() =>
                !string.IsNullOrWhiteSpace(sgbFileName)
                && packs.TryGetFile(sgbFileName, out var file)
                    ? new SgbFile(file)
                    : null
            );
        }
        #endregion
    }
}
