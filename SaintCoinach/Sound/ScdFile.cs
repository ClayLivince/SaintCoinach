using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace SaintCoinach.Sound
{
    public class ScdFile
    {
        #region Fields
        private bool _UseLittleEndian;
        internal byte[] _InputBuffer;
        #endregion

        #region Properties
        public IO.File SourceFile { get; private set; }
        public ScdHeader ScdHeader { get; private set; }
        public ScdEntryHeader[] EntryHeaders { get; private set; }

        // Nonzero offsets in directory order. Empty codecs still occupy their original slot.
        public IReadOnlyList<int> PresentSlots { get; private set; }
        public uint[][] Markers { get; private set; }
        public int SoundCount => ScdHeader.SoundCount;
        public int TrackCount => ScdHeader.TrackCount;
        public ScdEntry[] Entries { get; private set; }
        #endregion

        #region Constructor
        public ScdFile(IO.File sourceFile)
        {
            this.SourceFile = sourceFile ?? throw new ArgumentNullException("sourceFile");

            Decode();
        }
        #endregion

        #region Decode
        private void Decode()
        {
            _InputBuffer = SourceFile.GetData();

            if (_InputBuffer.Length < 16)
                throw new InvalidDataException("Truncated SCD header");
            Init();

            var fileHeaderSize = (ushort)ReadInt16(0x0E);
            if (fileHeaderSize < 16 || fileHeaderSize > _InputBuffer.Length - 28)
                throw new InvalidDataException("Invalid SCD header size");

            ReadScdHeader(fileHeaderSize);

            if (
                ScdHeader.EntryCount < 0
                || ScdHeader.EntryTableOffset < 0
                || ScdHeader.EntryTableOffset > _InputBuffer.Length - ScdHeader.EntryCount * 4
            )
                throw new InvalidDataException("Invalid SCD directory");
            Markers = new uint[ScdHeader.EntryCount][];
            var slots = new List<int>();
            var entryHeaders = new ScdEntryHeader[ScdHeader.EntryCount];
            var entryChunkOffsets = new int[ScdHeader.EntryCount];
            var entryDataOffsets = new int[ScdHeader.EntryCount];
            for (var i = 0; i < ScdHeader.EntryCount; ++i)
            {
                Markers[i] = Array.Empty<uint>();
                var headerOffset = ReadInt32(ScdHeader.EntryTableOffset + 4 * i);
                if (headerOffset == 0)
                    continue;
                if (headerOffset < 0 || headerOffset > _InputBuffer.Length - 32)
                    throw new InvalidDataException("Invalid SCD entry");
                slots.Add(i);
                entryHeaders[i] = ReadEntryHeader(headerOffset);

                entryChunkOffsets[i] =
                    headerOffset + System.Runtime.InteropServices.Marshal.SizeOf<ScdEntryHeader>();
                entryDataOffsets[i] = entryChunkOffsets[i];
                var h = entryHeaders[i];
                if (h.Codec == ScdCodec.Empty || h.DataSize == 0)
                    continue;
                int sub = entryChunkOffsets[i];
                if (
                    h.SamplesOffset < 0
                    || h.DataSize < 0
                    || (long)sub + h.SamplesOffset + h.DataSize > _InputBuffer.Length
                )
                    throw new InvalidDataException("Invalid SCD audio region");
                if ((h.AuxFlags & 1) != 0)
                {
                    if (h.SamplesOffset < 8)
                        throw new InvalidDataException("Truncated SCD aux chunk");
                    int size = ReadInt32(sub + 4);
                    if (size < 8 || size > h.SamplesOffset)
                        throw new InvalidDataException("Invalid SCD aux length");
                    entryDataOffsets[i] += size;
                    if (size >= 20 && _InputBuffer.AsSpan(sub, 4).SequenceEqual("MARK"u8))
                    {
                        int count = (int)
                            Math.Min((uint)ReadInt32(sub + 16), (uint)((size - 20) / 4));
                        Markers[i] = new uint[count];
                        for (int j = 0; j < count; j++)
                            Markers[i][j] = (uint)ReadInt32(sub + 20 + j * 4);
                    }
                }
            }

            PresentSlots = slots.AsReadOnly();
            EntryHeaders = entryHeaders;
            this.Entries = new ScdEntry[ScdHeader.EntryCount];
            for (var i = 0; i < ScdHeader.EntryCount; ++i)
                this.Entries[i] = CreateEntry(
                    entryHeaders[i],
                    entryChunkOffsets[i],
                    entryDataOffsets[i]
                );

            _InputBuffer = null;
        }

        private void Init()
        {
            // Check magic (SEDBSSCF)
            if (ReadInt64(0, false) != 0x5345444253534346)
                throw new InvalidDataException();

            // Check endianness
            var verBigEndian = ReadInt32(8, false);
            var verLittleEndian = ReadInt32(8, true);

            if (verBigEndian == 2 || verBigEndian == 3)
            {
                _UseLittleEndian = false;
            }
            else if (verLittleEndian == 2 || verLittleEndian == 3)
            {
                _UseLittleEndian = true;
            }
            else
                throw new InvalidDataException();
        }

        private void ReadScdHeader(int offset)
        {
            var h = new ScdHeader();

            h.SoundCount = (ushort)ReadInt16(offset + 0x00);
            h.TrackCount = (ushort)ReadInt16(offset + 0x02);
            h.EntryCount = ReadInt16(offset + 0x04);
            h.UnidentifiedAt06 = ReadInt16(offset + 0x06);
            h.TableOffset08 = ReadInt32(offset + 0x08);
            h.EntryTableOffset = ReadInt32(offset + 0x0C);
            h.TableOffset10 = ReadInt32(offset + 0x10);
            h.TableOffset14 = ReadInt32(offset + 0x14);
            h.TableOffset18 = ReadInt32(offset + 0x18);

            this.ScdHeader = h;
        }

        private ScdEntryHeader ReadEntryHeader(int offset)
        {
            var h = new ScdEntryHeader();

            h.DataSize = ReadInt32(offset + 0x00);
            h.ChannelCount = ReadInt32(offset + 0x04);
            h.Frequency = ReadInt32(offset + 0x08);
            h.Codec = (ScdCodec)ReadInt32(offset + 0x0C);
            h.LoopStartSample = ReadInt32(offset + 0x10);
            h.LoopEndSample = ReadInt32(offset + 0x14);
            h.SamplesOffset = ReadInt32(offset + 0x18);
            h.AuxFlags = unchecked((uint)ReadInt32(offset + 0x1C));

            return h;
        }

        private ScdEntry CreateEntry(ScdEntryHeader header, int chunksOffset, int dataOffset)
        {
            if (header.DataSize == 0 || header.Codec is ScdCodec.None or ScdCodec.Empty)
                return null;

            switch (header.Codec)
            {
                case ScdCodec.PCM
                    when _UseLittleEndian
                        && header.ChannelCount is >= 1 and <= 8
                        && header.Frequency is >= 1000 and <= 384000
                        && header.DataSize % (2 * header.ChannelCount) == 0:
                    return new ScdPcmEntry(this, header, chunksOffset + header.SamplesOffset);
                case ScdCodec.OGG:
                    return new ScdOggEntry(this, header, dataOffset);
                case ScdCodec.MSADPCM:
                    return new ScdAdpcmEntry(this, header, chunksOffset, dataOffset);
                case ScdCodec.HCA:
                    return new ScdHcaEntry(this, header, dataOffset);
                default:
                    return new ScdRawEntry(this, header, chunksOffset + header.SamplesOffset);
            }
        }
        #endregion

        #region Helpers

        internal short ReadInt16(int offset)
        {
            return ReadInt16(offset, _UseLittleEndian);
        }

        internal int ReadInt32(int offset)
        {
            return ReadInt32(offset, _UseLittleEndian);
        }

        internal long ReadInt64(int offset)
        {
            return ReadInt64(offset, _UseLittleEndian);
        }

        internal short ReadInt16(int offset, bool littleEndian)
        {
            var buffer = new byte[2];

            Array.Copy(_InputBuffer, offset, buffer, 0, buffer.Length);
            if (BitConverter.IsLittleEndian != littleEndian)
                Array.Reverse(buffer);

            return BitConverter.ToInt16(buffer, 0);
        }

        internal int ReadInt32(int offset, bool littleEndian)
        {
            var buffer = new byte[4];

            Array.Copy(_InputBuffer, offset, buffer, 0, buffer.Length);
            if (BitConverter.IsLittleEndian != littleEndian)
                Array.Reverse(buffer);

            return BitConverter.ToInt32(buffer, 0);
        }

        internal long ReadInt64(int offset, bool littleEndian)
        {
            var buffer = new byte[8];

            Array.Copy(_InputBuffer, offset, buffer, 0, buffer.Length);
            if (BitConverter.IsLittleEndian != littleEndian)
                Array.Reverse(buffer);

            return BitConverter.ToInt64(buffer, 0);
        }

        #endregion
    }
}
