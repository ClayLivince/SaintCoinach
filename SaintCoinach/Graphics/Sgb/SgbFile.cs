using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace SaintCoinach.Graphics.Sgb
{
    public class SgbFile
    {
        #region Struct
        [StructLayout(LayoutKind.Sequential)]
        public struct HeaderData
        {
            #region Fields

            public uint Magic1; // SGB1
            public uint FileSize;
            public uint Unknown1;
            public uint Magic2; // SCN1

            public uint Unknown10;
            public int SharedOffset;
            public uint Unknown18;
            public int Offset1C;

            public uint Unknown20;
            public int StatesOffset;
            public uint Unknown28;
            public uint Unknown2C;

            public uint Unknown30;
            public uint Unknown34;
            public uint Unknown38;
            public uint Unknown3C;

            public uint Unknown40;
            public uint Unknown44;
            public uint Unknown48;
            public uint Unknown4C;

            public uint Unknown50;
            public uint Unknown54;

            #endregion
        }
        #endregion

        #region Properties
        public HeaderData Header { get; private set; }
        public IO.File File { get; private set; }
        public Inspection.SceneMovement Movement { get; private set; } = new();
        public ISgbData[] Data { get; private set; }
        #endregion

        #region Constructor
        public SgbFile(IO.File file)
        {
            this.File = file;

            Build();
        }
        #endregion

        #region Build
        private void Build()
        {
            var buffer = File.GetData();
            var reader = new Inspection.AssetBuffer(buffer);
            if (reader.Tag(0) != "SGB1")
                throw new System.IO.InvalidDataException();
            var (section, body) = reader.LayerSection();
            // Preserve the public fixed header layout even if the file carries padding.
            var header = new byte[Marshal.SizeOf<HeaderData>()];
            reader.Data.Span[..12].CopyTo(header);
            reader.Data.Span.Slice(section, 8).CopyTo(header.AsSpan(12));
            reader.Slice(body, header.Length - 20).Data.Span.CopyTo(header.AsSpan(20));
            Header = header.ToStructure<HeaderData>(0);

            try
            {
                Movement = Inspection.SceneMovement.Read(buffer);
            }
            catch (Exception e)
                when (e is System.IO.InvalidDataException or ArgumentException or OverflowException)
            {
                System.Diagnostics.Debug.WriteLine(e.Message);
            }
            var data = new List<ISgbData>();

            foreach (
                int group in reader.Rows(
                    body + reader.ReadInt32(body),
                    reader.ReadInt32(body + 4),
                    16,
                    offset => offset
                )
            )
            {
                int offsets = group + reader.ReadInt32(group + 8);
                foreach (
                    int layer in reader.Rows(
                        offsets,
                        reader.ReadInt32(group + 12),
                        4,
                        offset => offsets + reader.ReadInt32(offset)
                    )
                )
                {
                    try
                    {
                        data.Add(new SgbGroup(this, buffer, group, layer));
                    }
                    catch (Exception e)
                        when (e
                                is System.IO.InvalidDataException
                                    or ArgumentException
                                    or OverflowException
                        )
                    {
                        System.Diagnostics.Debug.WriteLine(e.Message);
                    }
                }
            }
            // Older callers inspect the optional settings block separately.
            int settings = reader.ReadInt32(body + 8);
            if (settings > 0 && settings <= buffer.Length - body - 80)
            {
                try
                {
                    data.Add(new SgbGroup(this, buffer, body + settings, true));
                }
                catch (Exception e) when (e is not OutOfMemoryException)
                {
                    System.Diagnostics.Debug.WriteLine(e.Message);
                }
            }

            this.Data = data.ToArray();
        }
        #endregion
    }
}
