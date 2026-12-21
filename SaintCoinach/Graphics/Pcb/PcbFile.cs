using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace SaintCoinach.Graphics.Pcb
{
    // Keep the legacy surface for existing callers. Decode geometry only on demand.
    public class PcbFile
    {
        #region Struct
        [StructLayout(LayoutKind.Sequential)]
        public struct HeaderData
        {
            #region Fields

            public uint Unknown1;
            public uint Unknown2;
            public int EntryCount;
            public int IndicesCount;
            public ulong Padding;

            #endregion
        }
        #endregion

        #region Properties
        public HeaderData Header { get; private set; }
        public IO.File File { get; private set; }
        public List<PcbBlockEntry> Data { get; private set; }
        #endregion

        #region Constructor
        public PcbFile(IO.File file)
        {
            this.File = file;

            document = new Lazy<CollisionFile>(() => CollisionFile.Read(file.GetData()));
        }
        #endregion

        private readonly Lazy<CollisionFile> document;
        public CollisionFile Document => document.Value;
    }
}
