using System.Text;
using Playroma.Sound.Core.Audio;
using Playroma.Sound.Core.Envelopes;
using Playroma.Sound.Core.Generation;
using Playroma.Sound.Core.IO;
using Playroma.Sound.Core.Nodes;
using Playroma.Sound.Core.Rendering;

namespace Playroma.Sound.SelfTests;

internal static class Program
{
    private static readonly List<string> Failures = [];

    private static int Main()
    {
        Run(nameof(DeterministicNoiseProducesIdenticalOutput), DeterministicNoiseProducesIdenticalOutput);
        Run(nameof(DifferentSeedsProduceDifferentNoise), DifferentSeedsProduceDifferentNoise);
        Run(nameof(RendererReturnsExpectedFrameCount), RendererReturnsExpectedFrameCount);
        Run(nameof(OscillatorStaysFiniteAndBounded), OscillatorStaysFiniteAndBounded);
        Run(nameof(SegmentEnvelopeCompletes), SegmentEnvelopeCompletes);
        Run(nameof(WavWriterProducesValidHeaderAndSize), WavWriterProducesValidHeaderAndSize);
        Run(nameof(StreamingMatchesOfflineRendering), StreamingMatchesOfflineRendering);

        Console.WriteLine();
        if (Failures.Count == 0)
        {
            Console.WriteLine("All Playroma Sound Core self-tests passed.");
            return 0;
        }

        Console.Error.WriteLine($"{Failures.Count} self-test(s) failed:");
        foreach (string failure in Failures)
        {
            Console.Error.WriteLine($"  - {failure}");
        }

        return 1;
    }

    private static void DeterministicNoiseProducesIdenticalOutput()
    {
        var format = new AudioFormat(48_000, 2, 128);
        RenderedSound first = OfflineRenderer.Render(new NoiseNode(NoiseColor.Pink, 123), format, 0.1);
        RenderedSound second = OfflineRenderer.Render(new NoiseNode(NoiseColor.Pink, 123), format, 0.1);
        Assert(first.Samples.SequenceEqual(second.Samples), "Identically seeded noise differed.");
    }

    private static void DifferentSeedsProduceDifferentNoise()
    {
        var format = new AudioFormat(48_000, 1, 128);
        RenderedSound first = OfflineRenderer.Render(new NoiseNode(NoiseColor.White, 1), format, 0.02);
        RenderedSound second = OfflineRenderer.Render(new NoiseNode(NoiseColor.White, 2), format, 0.02);
        Assert(!first.Samples.SequenceEqual(second.Samples), "Different seeds produced identical noise.");
    }

    private static void RendererReturnsExpectedFrameCount()
    {
        var format = new AudioFormat(44_100, 2, 256);
        RenderedSound sound = OfflineRenderer.Render(new OscillatorNode(), format, 1.25);
        Assert(sound.FrameCount == 55_125, $"Expected 55,125 frames, got {sound.FrameCount}.");
        Assert(sound.Samples.Length == 110_250, "Interleaved sample count was incorrect.");
    }

    private static void OscillatorStaysFiniteAndBounded()
    {
        var format = new AudioFormat(48_000, 1, 512);

        foreach (Waveform waveform in Enum.GetValues<Waveform>())
        {
            RenderedSound sound = OfflineRenderer.Render(
                new OscillatorNode(waveform, 10_000, 0.8f),
                format,
                0.1);

            Assert(sound.Samples.All(float.IsFinite), $"{waveform} produced a non-finite sample.");
            Assert(AudioMath.Peak(sound.AsReadOnlySpan()) <= 1.001f, $"{waveform} exceeded the expected bound.");
        }
    }

    private static void SegmentEnvelopeCompletes()
    {
        var envelope = new SegmentEnvelope(
        [
            new EnvelopePoint(0, 0),
            new EnvelopePoint(0.01, 1),
            new EnvelopePoint(0.02, 0)
        ]);

        envelope.Prepare(1_000);
        for (int i = 0; i < 22; i++)
        {
            _ = envelope.NextValue();
        }

        Assert(envelope.IsComplete, "Envelope did not complete after its final sample.");
    }

    private static void WavWriterProducesValidHeaderAndSize()
    {
        var format = new AudioFormat(8_000, 1, 64);
        RenderedSound sound = OfflineRenderer.Render(new SilenceNode(), format, 0.1);

        using var stream = new MemoryStream();
        WavWriter.Write(stream, sound, WavEncoding.Pcm16, leaveOpen: true);
        byte[] bytes = stream.ToArray();

        Assert(Encoding.ASCII.GetString(bytes, 0, 4) == "RIFF", "Missing RIFF header.");
        Assert(Encoding.ASCII.GetString(bytes, 8, 4) == "WAVE", "Missing WAVE header.");
        Assert(bytes.Length == 44 + (sound.Samples.Length * 2), "WAV byte size was incorrect.");
    }

    private static void StreamingMatchesOfflineRendering()
    {
        var format = new AudioFormat(48_000, 2, 128);
        const double duration = 0.1;
        int frames = format.FramesFromSeconds(duration);

        RenderedSound offline = OfflineRenderer.Render(
            new OscillatorNode(Waveform.Saw, 220, 0.5f),
            format,
            duration);

        var stream = new ProceduralAudioStream(
            new OscillatorNode(Waveform.Saw, 220, 0.5f),
            format);

        float[] streamed = new float[frames * format.Channels];
        int framePosition = 0;

        while (framePosition < frames)
        {
            int block = Math.Min(format.BlockFrames, frames - framePosition);
            int sampleOffset = framePosition * format.Channels;
            stream.Read(streamed.AsSpan(sampleOffset, block * format.Channels), block);
            framePosition += block;
        }

        Assert(offline.Samples.SequenceEqual(streamed), "Streaming output differed from offline output.");
    }

    private static void Run(string name, Action test)
    {
        try
        {
            test();
            Console.WriteLine($"PASS  {name}");
        }
        catch (Exception exception)
        {
            Failures.Add($"{name}: {exception.Message}");
            Console.WriteLine($"FAIL  {name}");
        }
    }

    private static void Assert(bool condition, string message)
    {
        if (!condition)
        {
            throw new InvalidOperationException(message);
        }
    }
}
