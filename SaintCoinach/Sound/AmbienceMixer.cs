#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using SaintCoinach.IO;

namespace SaintCoinach.Sound;

public readonly record struct AmbientSource(string Path, float Gain, float Pan);

/// <summary>Single consumer. Only the active map loops and fading voices retain decoded samples.</summary>
public sealed class AmbienceMixer
{
    public const int SampleRate = 44100;
    private readonly PackCollection packs;
    private readonly Dictionary<string, Voice> voices = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> unavailable = new(StringComparer.OrdinalIgnoreCase);
    private Task<Voice?>? loading;
    private string loadingPath = "";
    private float[] mix = [];

    internal AmbienceMixer(PackCollection packs) => this.packs = packs;

    private sealed class Voice(byte[] data, WaveAudio.PcmInfo format, int start, int end)
    {
        private double position;
        private float left,
            right;
        public bool Silent => left == 0 && right == 0;
        public AmbientSource Source;

        public void Mix(Span<float> samples)
        {
            float targetLeft = Source.Gain * MathF.Sqrt(1 - Source.Pan);
            float targetRight = Source.Gain * MathF.Sqrt(1 + Source.Pan);
            const float step = 1f / (SampleRate * .6f);
            for (int index = 0; index < samples.Length; index += 2)
            {
                left += Math.Clamp(targetLeft - left, -step, step);
                right += Math.Clamp(targetRight - right, -step, step);
                int frame = (int)position;
                int next = frame + 1 == end ? start : frame + 1;
                float fraction = (float)(position - frame);
                float Interpolate(int channel) =>
                    float.Lerp(
                        BitConverter.ToInt16(
                            data,
                            format.DataOffset + 2 * (frame * format.Channels + channel)
                        ),
                        BitConverter.ToInt16(
                            data,
                            format.DataOffset + 2 * (next * format.Channels + channel)
                        ),
                        fraction
                    );
                samples[index] += left * Interpolate(0);
                samples[index + 1] += right * Interpolate(format.Channels - 1);
                position += (double)format.SampleRate / SampleRate;
                if (position >= end)
                    position = start + (position - end) % (end - start);
            }
        }
    }

    private async Task<Voice?> Decode(string path, CancellationToken token)
    {
        try
        {
            token.ThrowIfCancellationRequested();
            if (!packs.TryGetFile(path, out var file))
                return null;
            var entry = new ScdFile(file).Entries.FirstOrDefault(item => item?.CanPreview == true);
            if (entry == null)
                return null;
            using var stream = new MemoryStream();
            await WaveAudio.DecodeAsync(entry.GetDecoded(), stream, token).ConfigureAwait(false);
            var data = stream.GetBuffer();
            var format = WaveAudio.ReadPcm(data);
            int count = format.Length / (format.Channels * 2);
            if (count == 0 || format.Channels > 2)
                return null;
            var header = entry.Header;
            // Vorbis offsets in SCD refer to compressed data, not decoded frames.
            if (
                header.Codec is ScdCodec.MSADPCM or ScdCodec.PCM
                && header.LoopStartSample >= 0
                && header.LoopEndSample > header.LoopStartSample
                && header.LoopEndSample <= count
            )
                return new(data, format, header.LoopStartSample, header.LoopEndSample);
            return new(data, format, 0, count);
        }
        catch (Exception error)
            when (error is not (OperationCanceledException or OutOfMemoryException))
        {
            System.Diagnostics.Debug.WriteLine($"Cannot decode {path}: {error.Message}");
            return null;
        }
    }

    public void Render(AmbientSource[] sources, Span<short> stereo, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (stereo.Length % 2 != 0)
            throw new ArgumentException("Incomplete stereo frame.", nameof(stereo));
        if (mix.Length != stereo.Length)
            mix = new float[stereo.Length];
        else
            Array.Clear(mix);
        if (loading is { IsCompleted: true })
        {
            if (loading.GetAwaiter().GetResult() is { } voice)
                voices[loadingPath] = voice;
            else
                unavailable.Add(loadingPath);
            loading = null;
        }
        foreach (var voice in voices.Values)
            voice.Source = default;
        foreach (var source in sources)
        {
            if (voices.TryGetValue(source.Path, out var current))
                current.Source = source;
            else if (loading == null && !unavailable.Contains(source.Path))
            {
                loadingPath = source.Path;
                loading = Task.Run(() => Decode(source.Path, token), token);
            }
        }
        foreach (var (path, voice) in voices)
        {
            voice.Mix(mix);
            if (voice.Silent)
                voices.Remove(path);
        }
        for (int i = 0; i < mix.Length; i++)
            stereo[i] = (short)Math.Clamp(mix[i], short.MinValue, short.MaxValue);
    }
}
