#nullable enable
using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using NVorbis;
namespace SaintCoinach.Sound;

public static class WaveAudio
{
    public static string Extension(ReadOnlySpan<byte> bytes) =>
        bytes.StartsWith("OggS"u8) ? "ogg" : bytes.StartsWith("RIFF"u8) ? "wav" : "bin";

    public static async Task DecodeAsync(byte[] bytes, Stream destination, CancellationToken ct)
    {
        if (!destination.CanSeek || !destination.CanWrite) throw new ArgumentException("Expected a seekable, writable stream.");
        ct.ThrowIfCancellationRequested();
        destination.SetLength(0);
        destination.Position = 0;
        if (bytes.AsSpan().StartsWith("RIFF"u8) && bytes.Length>=44 && BitConverter.ToUInt16(bytes,20)==1)
            await destination.WriteAsync(bytes,ct);
        else
        {
            using var output=new BinaryWriter(destination,System.Text.Encoding.UTF8,leaveOpen:true);
            output.Seek(44,SeekOrigin.Begin);
            int channels,rate;
            if(bytes.AsSpan().StartsWith("OggS"u8))
            {
                using var ogg=new VorbisReader(new MemoryStream(bytes),true);
                int sourceChannels=ogg.Channels;
                if(sourceChannels is <1 or >8) throw new InvalidDataException("Unsupported channel count");
                channels=Math.Min(sourceChannels,2); rate=ogg.SampleRate;
                var buffer=new float[2048*sourceChannels];
                void Write(float sample)=>output.Write((short)Math.Clamp((int)(sample*32768),-32768,32767));
                int n;
                while((n=ogg.ReadSamples(buffer,0,buffer.Length))>0)
                {
                    ct.ThrowIfCancellationRequested();
                    if(sourceChannels<=2) { for(int i=0;i<n;i++) Write(buffer[i]); }
                    else for(int i=0;i<n;i+=sourceChannels)
                    {
                        // Vorbis order: front left, center, front right, surrounds, LFE (5.1).
                        bool center=sourceChannels!=4;
                        float mid=center?buffer[i+1]*0.7071f:0;
                        float l=buffer[i]+mid,r=buffer[i+(center?2:1)]+mid;
                        if(sourceChannels>=4)
                        {
                            l+=buffer[i+(center?3:2)]*0.7071f;
                            r+=buffer[i+(center?4:3)]*0.7071f;
                        }
                        if(sourceChannels==8){l+=buffer[i+5]*0.5f;r+=buffer[i+6]*0.5f;}
                        if(sourceChannels==7){l+=buffer[i+5]*0.5f;r+=buffer[i+5]*0.5f;}
                        Write(l*0.45f);Write(r*0.45f);
                    }
                    if(output.BaseStream.Length>268435456) throw new InvalidDataException("Preview exceeds 256 MiB");
                }
            }
            else if(bytes.AsSpan().StartsWith("RIFF"u8) && bytes.Length>=44 && BitConverter.ToUInt16(bytes,20)==2)
            {
                channels=BitConverter.ToUInt16(bytes,22);
                rate=BitConverter.ToInt32(bytes,24);
                DecodeAdpcm(bytes,channels,output,ct);
            }
            else throw new InvalidDataException("Unsupported SCD codec");
            int length=checked((int)output.BaseStream.Length-44);
            if(channels is <1 or >8 || rate is <1000 or >384000 || length<=0) throw new InvalidDataException("Bad audio format");
            output.Seek(0,SeekOrigin.Begin);
            output.Write("RIFF"u8); output.Write(length+36); output.Write("WAVEfmt "u8);
            output.Write(16); output.Write((short)1); output.Write((short)channels);
            output.Write(rate); output.Write(rate*channels*2); output.Write((short)(channels*2));
            output.Write((short)16); output.Write("data"u8); output.Write(length);
        }
    }
    // SCD stores the standard Microsoft ADPCM coefficient set implicitly.
    static void DecodeAdpcm(byte[] source,int channels,BinaryWriter output,CancellationToken ct)
    {
        int block=BitConverter.ToUInt16(source,32);
        if(channels is <1 or >2 || block<7*channels || !source.AsSpan(36,4).SequenceEqual("data"u8))
            throw new InvalidDataException("Bad ADPCM header");
        int[] a=[256,512,0,192,240,460,392], b=[0,-256,0,64,0,-208,-232];
        int[] adapt=[230,230,230,230,307,409,512,614,768,614,512,409,307,230,230,230];
        int[] predictor=new int[2],delta=new int[2],last=new int[2],prior=new int[2];
        void Sample(int c,int n)
        {
            int p=predictor[c];
            var value=(short)Math.Clamp((last[c]*a[p]+prior[c]*b[p])/256L+(n<8?n:n-16)*(long)delta[c],-32768,32767);
            delta[c]=(int)Math.Clamp(delta[c]*(long)adapt[n]/256,16,int.MaxValue);
            prior[c]=last[c]; last[c]=value; output.Write(value);
        }
        for(int start=44;start<source.Length;start+=block)
        {
            ct.ThrowIfCancellationRequested();
            int end=Math.Min(start+block,source.Length);
            if(end-start<channels*7 || output.BaseStream.Length>268435456) throw new InvalidDataException("Bad ADPCM block");
            for(int c=0;c<channels;c++)
            {
                predictor[c]=source[start+c];
                if(predictor[c]>=7) throw new InvalidDataException("Unknown ADPCM predictor");
                delta[c]=BitConverter.ToUInt16(source,start+channels+2*c);
                last[c]=BitConverter.ToInt16(source,start+3*channels+2*c);
                prior[c]=BitConverter.ToInt16(source,start+5*channels+2*c);
            }
            for(int c=0;c<channels;c++) output.Write((short)prior[c]);
            for(int c=0;c<channels;c++) output.Write((short)last[c]);
            for(int i=start+7*channels;i<end;i++) { Sample(0,source[i]>>4); Sample(channels-1,source[i]&15); }
        }
    }

    public readonly record struct PcmInfo(int FormatOffset, int DataOffset, int Length,
        int BytesPerSecond, int Channels, int SampleRate);

    public static PcmInfo ReadPcm(byte[] data)
    {
        if (!data.AsSpan().StartsWith("RIFF"u8) || data.Length<12 || !data.AsSpan(8,4).SequenceEqual("WAVE"u8))
            throw new InvalidDataException("Invalid WAV header.");
        int fmt = -1, start = -1, length = 0;
        for (int i = 12; i <= data.Length - 8;)
        {
            int size = BitConverter.ToInt32(data,i+4);
            if (size < 0 || size > data.Length-i-8) throw new InvalidDataException("Bad WAV chunk");
            if (data.AsSpan(i,4).SequenceEqual("fmt "u8) && size >= 16) fmt = i+8;
            if (data.AsSpan(i,4).SequenceEqual("data"u8)) { start = i+8; length = size; break; }
            i += 8+size+(size&1);
        }
        if (fmt < 0 || length == 0 || BitConverter.ToUInt16(data,fmt) != 1) throw new InvalidDataException("Expected PCM WAV");
        int rate = BitConverter.ToInt32(data,fmt+8);
        if(rate<=0)throw new InvalidDataException("Invalid byte rate.");
        return new(fmt,start,length,rate,BitConverter.ToUInt16(data,fmt+2),BitConverter.ToInt32(data,fmt+4));
    }
}
