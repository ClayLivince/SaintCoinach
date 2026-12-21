using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace SaintCoinach.Graphics.Sgb
{
    public class SgbGroup : ISgbData
    {
        #region Struct
        [StructLayout(LayoutKind.Sequential)]
        public struct HeaderData
        {
            #region Fields

            public SgbDataType Type;
            public int NameOffset;
            public uint Unknown08;
            public uint Unknown0C;

            public uint Unknown10;
            public uint Unknown14;
            public uint Unknown18;
            public uint Unknown1C;

            public int EntryCount;
            public uint Unknown24;
            public uint Unknown28;
            public uint Unknown2C;

            public uint Unknown30;
            public uint Unknown34;
            public uint Unknown38;
            public uint Unknown3C;

            public uint Unknown40;
            public uint Unknown44;

            #endregion
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct Offset1CHeaderData
        {
            #region Fields

            public SgbDataType Type;
            public int NameOffset;
            public uint Unknown08;

            public int EntryCount;
            public uint Unknown14;
            public int ModelFileOffset;
            public Vector3 UnknownFloat3;
            public Vector3 UnknownFloat3_2;
            public int StateOffset;
            public int ModelFileOffset2;
            public uint Unknown3;
            public float Unknown4;
            public int NameOffset2;
            public Vector3 UnknownFloat3_3;

            #endregion
        }
        #endregion

        #region Properties
        public HeaderData Header { get; private set; }
        public Offset1CHeaderData Offset1CHeader { get; private set; }
        SgbDataType ISgbData.Type
        {
            get { return Header.Type; }
        }
        public string Name,
            ModelFile1,
            ModelFile2,
            ModelFile3; // { get; private set; }
        public List<string> States;
        public SgbFile Parent { get; private set; }
        public ISgbGroupEntry[] Entries { get; private set; }
        #endregion

        #region Constructor

        public bool Visible { get; private set; } = true;
        public uint LayerId { get; private set; }
        public string LayerName { get; private set; }

        public SgbGroup(SgbFile parent, byte[] buffer, int offset, bool isOffset1C = false)
            : this(parent, buffer, offset, isOffset1C ? -1 : FirstLayer(buffer, offset)) { }

        static int FirstLayer(byte[] buffer, int offset)
        {
            var reader = new Inspection.AssetBuffer(buffer);
            int table = offset + reader.ReadInt32(offset + 8);
            return table + reader.ReadInt32(table);
        }

        internal SgbGroup(SgbFile parent, byte[] buffer, int offset, int layer)
        {
            this.Parent = parent;

            var entriesOffset = offset;
            int count = 0;
            if (layer == -1)
            {
                this.Header = buffer.ToStructure<HeaderData>(entriesOffset);
                this.Offset1CHeader = buffer.ToStructure<Offset1CHeaderData>(ref entriesOffset);
                this.Name = buffer.ReadString(offset + Offset1CHeader.NameOffset);
                this.ModelFile1 = buffer.ReadString(offset + Offset1CHeader.ModelFileOffset + 1);
                this.ModelFile2 = buffer.ReadString(offset + Offset1CHeader.ModelFileOffset2 + 1);
                this.ModelFile3 = buffer.ReadString(offset + Offset1CHeader.NameOffset2 + 64);

                count = Offset1CHeader.EntryCount;
                if (count < 0 || count > (buffer.Length - entriesOffset) / 24)
                    throw new System.IO.InvalidDataException("Invalid SGB settings size");
                Entries = new ISgbGroupEntry[count];

                for (var i = 0; i < count; ++i)
                {
                    try
                    {
                        var entryOffset = entriesOffset + (i * 24);
                        Entries[i] = new SgbGroup1CEntry(
                            parent.File.Pack.Collection,
                            buffer,
                            entryOffset
                        );
                        break;
                    }
                    catch (Exception e)
                    {
                        System.Diagnostics.Debug.WriteLine(e.Message);
                    }
                }
            }
            else
            {
                var reader = new Inspection.AssetBuffer(buffer);
                LayerId = reader.ReadUInt32(layer);
                LayerName = reader.Text(layer + reader.ReadInt32(layer + 4));
                Visible = reader.ReadByte(layer + 16) != 0;
                entriesOffset = layer + reader.ReadInt32(layer + 8);
                count = reader.ReadInt32(layer + 12);
                reader.Check(entriesOffset, checked(count * 4));
                var header = buffer.ToStructure<HeaderData>(reader.Check(offset, 72));
                header.EntryCount = count;
                Header = header;
                Name = reader.Text(offset + Header.NameOffset);
                Entries = new ISgbGroupEntry[count];

                for (var i = 0; i < count; ++i)
                {
                    try
                    {
                        var entryOffset = reader.Check(
                            entriesOffset + reader.ReadInt32(entriesOffset + i * 4),
                            48
                        );

                        var type = (SgbGroupEntryType)BitConverter.ToInt32(buffer, entryOffset);
                        var typeStr = ((Lgb.LgbEntryType)type).ToString();
                        switch (type)
                        {
                            case SgbGroupEntryType.Model:
                                Entries[i] = new SgbModelEntry(
                                    Parent.File.Pack.Collection,
                                    buffer,
                                    entryOffset
                                );
                                break;
                            case SgbGroupEntryType.Gimmick:
                                Entries[i] = new SgbGimmickEntry(
                                    Parent.File.Pack.Collection,
                                    buffer,
                                    entryOffset
                                );
                                break;
                            case SgbGroupEntryType.Light:
                                Entries[i] = new SgbLightEntry(
                                    Parent.File.Pack.Collection,
                                    buffer,
                                    entryOffset
                                );
                                break;
                            case SgbGroupEntryType.Vfx:
                                Entries[i] = new SgbVfxEntry(
                                    Parent.File.Pack.Collection,
                                    buffer,
                                    entryOffset
                                );
                                break;
                            default:
                                //System.Diagnostics.Trace.WriteLine(string.Format("{0}: Type {1} at 0x{2:X} in {3}", Parent.File.Path, type, entryOffset, Name));
                                break;
                            // TODO: Work out other parts.
                        }
                    }
                    catch (Exception e)
                    {
                        System.Diagnostics.Debug.WriteLine(e.Message);
                    }
                }
            }
        }
        #endregion
    }
}
