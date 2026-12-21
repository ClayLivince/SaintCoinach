using System;

namespace SaintCoinach.Sound
{
    public abstract class ScdEntry
    {
        #region Fields

        #endregion

        #region Properties
        public ScdFile File { get; private set; }
        public ScdEntryHeader Header { get; private set; }
        #endregion

        #region Constructor
        protected ScdEntry(ScdFile file, ScdEntryHeader header)
        {
            this.File = file;
            this.Header = header;
        }
        #endregion

        public virtual bool CanPreview => true;
        public virtual string ExportExtension => WaveAudio.Extension(GetDecoded());
        public abstract byte[] GetDecoded();
    }

    /// <summary>Encoded sample bytes for streams without a standalone decoder.</summary>
    public sealed class ScdRawEntry : ScdEntry
    {
        #region Fields

        readonly byte[] samples;

        #endregion

        internal ScdRawEntry(ScdFile file, ScdEntryHeader header, int offset)
            : base(file, header)
        {
            samples = file._InputBuffer.AsSpan(offset, header.DataSize).ToArray();
        }

        #region Properties

        public override bool CanPreview =>
            Header.Codec switch
            {
                ScdCodec.MP3 => WaveAudio.IsMp3(samples),
                ScdCodec.Atrac9 => WaveAudio.IsAt9(samples),
                _ => false,
            };
        public override string ExportExtension =>
            Header.Codec switch
            {
                ScdCodec.MP3 => "mp3",
                ScdCodec.Atrac9 when CanPreview => "at9",
                ScdCodec.PCM => "pcm",
                _ => "bin",
            };

        #endregion

        public override byte[] GetDecoded() => samples;
    }

    public sealed class ScdPcmEntry : ScdEntry
    {
        readonly byte[] wave;

        internal ScdPcmEntry(ScdFile file, ScdEntryHeader header, int offset)
            : base(file, header)
        {
            wave = WaveAudio.WrapPcm16(
                file._InputBuffer.AsSpan(offset, header.DataSize),
                header.ChannelCount,
                header.Frequency
            );
        }

        public override byte[] GetDecoded() => wave;
    }
}
