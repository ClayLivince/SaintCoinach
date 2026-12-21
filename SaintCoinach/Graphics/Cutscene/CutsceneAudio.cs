#nullable enable
using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using SaintCoinach.Inspection;
using SaintCoinach.Sound;

namespace SaintCoinach.Graphics.Cutscene;

public sealed record CutsceneAudio(CutsceneSound Cue, byte[] Pcm, float End)
{
    public float LoopStart { get; init; }
    public float LoopEnd { get; init; }

    public (int Cycle, double Seconds) MusicPosition(double frame)
    {
        double duration = End - Cue.Start;
        double end = LoopEnd > LoopStart ? LoopEnd : duration;
        double span = end - LoopStart;
        if (span <= 0 || frame < end)
            return (0, Math.Max(0, frame) / CutsceneSequence.FramesPerSecond);
        return (
            1 + (int)((frame - end) / span),
            (LoopStart + (frame - end) % span) / CutsceneSequence.FramesPerSecond
        );
    }

    public static async Task<CutsceneAudio> Decode(
        IO.PackCollection packs,
        CutsceneSound cue,
        CancellationToken token
    )
    {
        token.ThrowIfCancellationRequested();
        var file = packs.GetFile(cue.Path) ?? throw new FileNotFoundException(cue.Path);
        if (file is IO.FileDefault raw && raw.UncompressedLength > 64L << 20)
            throw new InvalidDataException("Large SCD");
        var container = new ScdFile(file);
        if ((uint)cue.Entry >= container.PresentSlots.Count)
            throw new InvalidDataException("Missing SCD entry");
        int slot = container.PresentSlots[cue.Entry];
        var entry =
            container.Entries[slot] ?? throw new InvalidDataException($"Empty SCD slot {slot}");
        using var output = new MemoryStream();
        await WaveAudio.DecodeAsync(entry.GetDecoded(), output, token).ConfigureAwait(false);
        var data = output.ToArray();
        var info = WaveAudio.ReadPcm(data);
        var header = entry.Header;
        bool validLoop =
            header.LoopStartSample >= 0
            && header.LoopEndSample > header.LoopStartSample
            && header.LoopEndSample <= info.Length / (info.BytesPerSecond / info.SampleRate);
        float frameScale = (float)CutsceneSequence.FramesPerSecond / info.SampleRate;
        return new(
            cue,
            data,
            cue.Start + info.Length * (float)CutsceneSequence.FramesPerSecond / info.BytesPerSecond
        )
        {
            LoopStart = validLoop ? header.LoopStartSample * frameScale : 0,
            LoopEnd = validLoop ? header.LoopEndSample * frameScale : 0,
        };
    }
}
