using System;
using System.Runtime.InteropServices;

namespace SaintCoinach.Graphics.Lgb
{
    public class LgbFile
    {
        #region Struct
        [StructLayout(LayoutKind.Sequential)]
        public struct HeaderData
        {
            #region Fields

            public uint Magic1; // LGB1
            public uint FileSize;
            public uint SectionCount;
            public uint Magic2; // LGP1
            public uint SectionSize;
            public int GroupId;
            public int NameOffset;
            public int LayerTableOffset;
            public int GroupCount;

            #endregion
        }
        #endregion

        #region Properties
        public HeaderData Header { get; private set; }
        public IO.File File { get; private set; }
        public LgbGroup[] Groups { get; private set; }
        #endregion

        #region Constructor
        public LgbFile(IO.File file)
        {
            this.File = file;

            Build();
        }
        #endregion

        #region Build
        private void Build()
        {
            var buffer = File.GetData();
            var layout = Inspection.LayoutFile.Read(buffer);
            Header =
                layout.LayerGroupHeader
                ?? throw new System.IO.InvalidDataException("Expected LGB1");
            var layers = layout.Groups[0].Layers;
            Groups = Array.ConvertAll(layers, layer => new LgbGroup(this, buffer, layer));
        }
        #endregion
    }
}
