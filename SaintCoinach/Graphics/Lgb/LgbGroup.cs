using System;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace SaintCoinach.Graphics.Lgb
{
    public sealed record LgbEnvironmentEntry(int Id, string AmbientPath) : ILgbEntry
    {
        public LgbEntryType Type => LgbEntryType.EnvLocation;
    }

    public sealed record LgbPointEntry(Inspection.LayerInstance Instance) : ILgbEntry
    {
        public LgbEntryType Type => (LgbEntryType)Instance.Kind;
    }

    public class LgbGroup
    {
        #region Struct
        [StructLayout(LayoutKind.Sequential)]
        public struct HeaderData
        {
            #region Fields

            public uint LayerId; // 0x00  Key
            public int GroupNameOffset; // 0x04
            public int EntriesOffset; // 0x08
            public int EntryCount; // 0x0C
            public byte Visible; // 0x10
            public byte ToolModeReadOnly;
            public byte BushLayer;
            public byte Ps3Visible;
            public int LayerSetReference; // 0x14
            public ushort FestivalId; // 0x18
            public ushort FestivalPhaseId; // 0x1A
            public uint Unknown5; // 0x1C

            // Legacy SC calls this MapIndex. It is a candidate subdivision key,
            // not a confirmed Map row. The extension is absent in shorter headers.
            public uint MapIndex; // 0x20
            public int BehaviourTableOffset;
            public int BehaviourCount;
            public uint Unknown9;
            public uint Unknown10;
            public uint Unknown11;

            #endregion
        }
        #endregion

        #region Properties
        public LgbFile Parent { get; private set; }
        public HeaderData Header { get; private set; }
        public string Name { get; private set; }
        public ILgbEntry[] Entries { get; private set; }
        public Inspection.ObjectBehaviourReference[] Behaviours { get; }
        #endregion

        #region Constructor
        internal LgbGroup(LgbFile parent, byte[] buffer, Inspection.LayoutLayer layer)
        {
            Parent = parent;
            Header = layer.Header;
            Behaviours = layer.Behaviours;
            Name = layer.Name;
            Entries = new ILgbEntry[layer.Objects.Length];
            for (var i = 0; i < Entries.Length; ++i)
            {
                int entryOffset = layer.Objects[i].Offset;
                var type = (LgbEntryType)BitConverter.ToInt32(buffer, entryOffset);

                try
                {
                    switch (type)
                    {
                        case LgbEntryType.Model:
                            Entries[i] = new LgbModelEntry(
                                Parent.File.Pack.Collection,
                                buffer,
                                entryOffset
                            );
                            break;
                        case LgbEntryType.Gimmick:
                        case LgbEntryType.SharedGroup15:
                            Entries[i] = new LgbGimmickEntry(
                                Parent.File.Pack.Collection,
                                buffer,
                                entryOffset
                            );
                            break;
                        case LgbEntryType.EnvLocation:
                            int relative = BitConverter.ToInt32(buffer, entryOffset + 48);
                            if (relative > 0 && relative < buffer.Length - entryOffset)
                                Entries[i] = new LgbEnvironmentEntry(
                                    BitConverter.ToInt32(buffer, entryOffset + 4),
                                    buffer.ReadString(entryOffset + relative)
                                );
                            break;
                        case LgbEntryType.Aetheryte:
                        case LgbEntryType.EventObject:
                            Entries[i] = new LgbEventObjectEntry(
                                Parent.File.Pack.Collection,
                                buffer,
                                entryOffset
                            );
                            break;
                        case LgbEntryType.Light:
                            Entries[i] = new LgbLightEntry(
                                Parent.File.Pack.Collection,
                                buffer,
                                entryOffset
                            );
                            break;
                        case LgbEntryType.EventNpc:
                            Entries[i] = new LgbENpcEntry(
                                Parent.File.Pack.Collection,
                                buffer,
                                entryOffset
                            );
                            break;
                        case LgbEntryType.Vfx:
                            Entries[i] = new LgbVfxEntry(
                                Parent.File.Pack.Collection,
                                buffer,
                                entryOffset
                            );
                            break;
                        case LgbEntryType.EventRange:
                        case LgbEntryType.FateRange:
                            Entries[i] = new LgbFateRangeEntry(
                                Parent.File.Pack.Collection,
                                buffer,
                                entryOffset
                            );
                            break;
                        default:
                            Entries[i] = new LgbPointEntry(layer.Objects[i].Read());
                            break;
                    }
                }
                catch (Exception ex)
                {
                    Debug.WriteLine(
                        $"{Parent.File.Path} {type} at 0x{entryOffset:X} in {Name} failure: {ex.Message}"
                    );
                }
            }
        }
        #endregion

        public override string ToString() => Name ?? "(null)";
    }
}
