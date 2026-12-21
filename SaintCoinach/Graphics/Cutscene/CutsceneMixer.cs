#nullable enable
using System;
using System.Runtime.InteropServices;
using SaintCoinach.Inspection;
using SaintCoinach.Sound;

namespace SaintCoinach.Graphics.Cutscene;

/// <summary>Mixes consecutive stereo PCM blocks against the CUTB clock, independently of video refresh.</summary>
public sealed class CutsceneMixer(double startFrame)
{
    #region Fields

    public const int SampleRate = 48000;
    const int FrameRate = CutsceneSequence.FramesPerSecond;
    const int SamplesPerFrame = SampleRate / FrameRate;
    long cursor = checked((long)Math.Round(startFrame * SamplesPerFrame));
    float[] mixed = [];
    const int Radius = 8;
    const int Phases = 512;
    static readonly float[] Interpolation = BuildKernel(1);
    float[]? downsampling;
    int downsamplingRate;

    #endregion

    public void Render(ReadOnlySpan<CutsceneAudio> sounds, CutsceneAudio? music, Span<short> output)
    {
        if (output.Length % 2 != 0)
            throw new ArgumentException("Expected interleaved stereo", nameof(output));
        if (mixed.Length != output.Length)
            mixed = new float[output.Length];
        else
            Array.Clear(mixed);
        long end = cursor + output.Length / 2;
        foreach (var clip in sounds)
        {
            if (
                clip.Cue.Start * (long)SamplesPerFrame >= end
                || clip.End * (double)SamplesPerFrame <= cursor
            )
                continue;
            Mix(clip, false);
        }
        if (music != null)
            Mix(music, true);
        for (int i = 0; i < output.Length; i++)
        {
            // Leave normal dialogue untouched. Round off peaks only where tracks overlap.
            float sample = mixed[i];
            const float knee = 29000;
            if (MathF.Abs(sample) > knee)
                sample = MathF.CopySign(
                    knee + (32767 - knee) * MathF.Tanh((MathF.Abs(sample) - knee) / (32767 - knee)),
                    sample
                );
            output[i] = (short)Math.Clamp(MathF.Round(sample), short.MinValue, short.MaxValue);
        }
        cursor = end;
    }

    // Many SCD entries use slightly different rates near 44.1 kHz. A shared
    // windowed-sinc table preserves treble without rounding the source clock.
    static float[] BuildKernel(double cutoff)
    {
        static double Sinc(double value) =>
            value == 0 ? 1 : Math.Sin(Math.PI * value) / (Math.PI * value);
        var kernel = new float[(Phases + 1) * Radius * 2];
        for (int phase = 0; phase <= Phases; phase++)
        {
            int offset = phase * Radius * 2;
            double fraction = (double)phase / Phases;
            float total = 0;
            for (int tap = 0; tap < Radius * 2; tap++)
            {
                double distance = tap - Radius + 1 - fraction;
                float weight = (float)(Sinc(distance * cutoff) * Sinc(distance / Radius));
                kernel[offset + tap] = weight;
                total += weight;
            }
            for (int tap = 0; tap < Radius * 2; tap++)
                kernel[offset + tap] /= total;
        }
        return kernel;
    }

    void Mix(CutsceneAudio clip, bool loop)
    {
        var info = WaveAudio.ReadPcm(clip.Pcm);
        int channels = info.Channels;
        if (channels is not (1 or 2) || info.SampleRate <= 0)
            return;
        var pcm = MemoryMarshal.Cast<byte, short>(clip.Pcm.AsSpan(info.DataOffset, info.Length));
        int length = pcm.Length / channels;
        int start = 0;
        if (loop && clip.LoopEnd > clip.LoopStart)
        {
            start = Math.Clamp(
                (int)Math.Round(clip.LoopStart * info.SampleRate / FrameRate),
                0,
                length
            );
            length = Math.Clamp(
                (int)Math.Round(clip.LoopEnd * info.SampleRate / FrameRate),
                0,
                length
            );
        }
        if (length <= start)
            return;
        long relative = cursor - (long)clip.Cue.Start * SamplesPerFrame;
        double ratio = (double)info.SampleRate / SampleRate;
        var kernel = Interpolation;
        if (info.SampleRate > SampleRate)
        {
            if (downsampling == null || downsamplingRate != info.SampleRate)
            {
                downsampling = BuildKernel(1 / ratio);
                downsamplingRate = info.SampleRate;
            }
            kernel = downsampling;
        }
        float gain = loop ? 0.5f : 1;
        for (int index = 0; index < mixed.Length; index += 2, relative++)
        {
            if (relative < 0)
                continue;
            double position = relative * ratio;
            if (position >= length)
            {
                if (!loop)
                    break;
                position = start + (position - start) % (length - start);
            }
            int current = (int)position;
            if (info.SampleRate == SampleRate)
            {
                int source = current * channels;
                mixed[index] += pcm[source] * gain;
                mixed[index + 1] += pcm[source + channels - 1] * gain;
                continue;
            }
            int offset = (int)Math.Round((position - current) * Phases) * Radius * 2;
            float left = 0,
                right = 0;
            for (int tap = 0; tap < Radius * 2; tap++)
            {
                int sample = current + tap - Radius + 1;
                if (loop && sample >= length)
                    sample = start + (sample - length) % (length - start);
                else if (loop && sample < start && relative * ratio >= length)
                    sample = length - 1 - (start - 1 - sample) % (length - start);
                int source = Math.Clamp(sample, 0, length - 1) * channels;
                float weight = kernel[offset + tap];
                left += pcm[source] * weight;
                right += pcm[source + channels - 1] * weight;
            }
            mixed[index] += left * gain;
            mixed[index + 1] += right * gain;
        }
    }
}
