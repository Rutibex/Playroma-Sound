using Playroma.Sound.Core.Audio;
using Playroma.Sound.Core.Generation;
using Playroma.Sound.Core.Nodes;
using Playroma.Sound.Core.Rendering;
using Playroma.Sound.Dsp.Analysis;
using Playroma.Sound.Dsp.Delay;
using Playroma.Sound.Dsp.Distortion;
using Playroma.Sound.Dsp.Dynamics;
using Playroma.Sound.Dsp.Filters;
using Playroma.Sound.Dsp.Modulation;
using Playroma.Sound.Dsp.Parameters;
using Playroma.Sound.Dsp.Processing;
using Playroma.Sound.Dsp.Resampling;
using Playroma.Sound.Dsp.Reverb;

namespace Playroma.Sound.Dsp.SelfTests;

internal static class Program
{
    private static readonly List<string> Failures = [];

    private static int Main()
    {
        Run(nameof(ParameterSmoothingConverges), ParameterSmoothingConverges);
        Run(nameof(BiquadFiltersStayFinite), BiquadFiltersStayFinite);
        Run(nameof(StateVariableFilterStaysFiniteAtExtremeSettings), StateVariableFilterStaysFiniteAtExtremeSettings);
        Run(nameof(DelayProducesExpectedImpulse), DelayProducesExpectedImpulse);
        Run(nameof(LimiterRespectsCeiling), LimiterRespectsCeiling);
        Run(nameof(CompressorReducesSustainedSignal), CompressorReducesSustainedSignal);
        Run(nameof(ReverbResetIsDeterministic), ReverbResetIsDeterministic);
        Run(nameof(LinearResamplerReturnsExpectedFrameCount), LinearResamplerReturnsExpectedFrameCount);
        Run(nameof(WindowedSincResamplerStaysFinite), WindowedSincResamplerStaysFinite);
        Run(nameof(SpectrumAnalyzerFindsKnownSineBin), SpectrumAnalyzerFindsKnownSineBin);
        Run(nameof(AudioAnalyzerReportsExpectedMetrics), AudioAnalyzerReportsExpectedMetrics);
        Run(nameof(ProcessorNodeStreamingMatchesOffline), ProcessorNodeStreamingMatchesOffline);
        Run(nameof(SampleAndHoldIsDeterministic), SampleAndHoldIsDeterministic);
        Run(nameof(ChannelConversionProducesExpectedShape), ChannelConversionProducesExpectedShape);
        Run(nameof(LookAheadLimiterReportsLatencyAndLimitsPeak), LookAheadLimiterReportsLatencyAndLimitsPeak);
        Run(nameof(MultiTapDelayProducesConfiguredTap), MultiTapDelayProducesConfiguredTap);
        Run(nameof(AdditionalDynamicsStayFinite), AdditionalDynamicsStayFinite);
        Run(nameof(MeteringProcessorPublishesSnapshot), MeteringProcessorPublishesSnapshot);
        Run(nameof(PreparedProcessingDoesNotAllocate), PreparedProcessingDoesNotAllocate);

        Console.WriteLine();
        if (Failures.Count == 0)
        {
            Console.WriteLine("All Playroma Sound DSP self-tests passed.");
            return 0;
        }

        Console.Error.WriteLine($"{Failures.Count} DSP self-test(s) failed:");
        foreach (string failure in Failures)
        {
            Console.Error.WriteLine($"  - {failure}");
        }

        return 1;
    }

    private static void ParameterSmoothingConverges()
    {
        var parameter = new AudioParameter(
            new ParameterMetadata("test", "Test", string.Empty, 0f, 1f, 0f),
            SmoothingMode.Linear,
            0.01);
        parameter.Prepare(10_000);
        parameter.SetValue(1f);

        float first = parameter.NextValue();
        float last = first;
        for (int i = 1; i < 100; i++)
        {
            last = parameter.NextValue();
        }

        Assert(first > 0f && first < 1f, "Linear smoothing did not begin with an intermediate value.");
        Assert(MathF.Abs(last - 1f) < 0.0001f, $"Parameter ended at {last} instead of one.");
    }

    private static void BiquadFiltersStayFinite()
    {
        var format = new AudioFormat(48_000, 2, 256);
        foreach (BiquadFilterType type in Enum.GetValues<BiquadFilterType>())
        {
            var filter = new BiquadFilterProcessor(type);
            filter.Frequency.SetValue(17_000f);
            filter.Q.SetValue(12f);
            filter.GainDecibels.SetValue(18f);
            filter.Prepare(format);

            for (int i = 0; i < 32; i++)
            {
                float[] block = CreateSineBlock(format, 997f, 0.8f);
                filter.Process(block, format.BlockFrames);
                Assert(block.All(float.IsFinite), $"{type} produced a non-finite sample.");
            }
        }
    }

    private static void StateVariableFilterStaysFiniteAtExtremeSettings()
    {
        var format = new AudioFormat(48_000, 2, 128);
        var filter = new StateVariableFilterProcessor(StateVariableFilterMode.BandPass);
        filter.Frequency.SetValue(23_000f);
        filter.Resonance.SetValue(20f);
        filter.Drive.SetValue(4f);
        filter.Prepare(format);
        for (int i = 0; i < 64; i++)
        {
            float[] block = CreateSineBlock(format, 2_000f, 1f);
            filter.Process(block, format.BlockFrames);
            Assert(block.All(float.IsFinite), "State-variable filter became non-finite.");
        }
    }

    private static void DelayProducesExpectedImpulse()
    {
        var format = new AudioFormat(8_000, 1, 128);
        var delay = new DelayProcessor(1.0);
        delay.DelayMilliseconds.SetValue(10f);
        delay.Feedback.SetValue(0f);
        delay.Wet.SetValue(1f);
        delay.Dry.SetValue(0f);
        delay.Prepare(format);

        float[] block = new float[format.BlockFrames];
        block[0] = 1f;
        delay.Process(block, format.BlockFrames);

        Assert(MathF.Abs(block[80] - 1f) < 0.0001f, $"Expected delayed impulse at frame 80, got {block[80]}.");
        Assert(MathF.Abs(block[0]) < 0.0001f, "Dry impulse leaked into wet-only output.");
    }

    private static void LimiterRespectsCeiling()
    {
        var format = new AudioFormat(48_000, 2, 128);
        var limiter = new LimiterProcessor();
        limiter.CeilingDecibels.SetValue(-6f);
        limiter.Prepare(format);
        float[] block = Enumerable.Repeat(2f, format.SamplesPerBlock).ToArray();
        limiter.Process(block, format.BlockFrames);
        float ceiling = AudioMath.DecibelsToLinear(-6f);
        Assert(AudioMath.Peak(block) <= ceiling + 0.0001f, "Limiter exceeded its configured ceiling.");
    }

    private static void CompressorReducesSustainedSignal()
    {
        var format = new AudioFormat(48_000, 1, 512);
        var compressor = new CompressorProcessor();
        compressor.ThresholdDecibels.SetValue(-24f);
        compressor.Ratio.SetValue(10f);
        compressor.KneeDecibels.SetValue(0f);
        compressor.AttackMilliseconds.SetValue(0.1f);
        compressor.ReleaseMilliseconds.SetValue(100f);
        compressor.Prepare(format);
        float[] block = Enumerable.Repeat(0.8f, format.SamplesPerBlock).ToArray();

        for (int i = 0; i < 10; i++)
        {
            compressor.Process(block, format.BlockFrames);
        }

        Assert(block.Average(MathF.Abs) < 0.35f, "Compressor did not significantly reduce the sustained signal.");
    }

    private static void ReverbResetIsDeterministic()
    {
        var format = new AudioFormat(48_000, 2, 512);
        var reverb = new AlgorithmicReverbProcessor();
        reverb.Wet.SetValue(0.7f);
        reverb.Dry.SetValue(0.2f);
        reverb.Prepare(format);

        float[] first = new float[format.SamplesPerBlock];
        first[0] = 1f;
        first[1] = 1f;
        reverb.Process(first, format.BlockFrames);

        reverb.Reset();
        float[] second = new float[format.SamplesPerBlock];
        second[0] = 1f;
        second[1] = 1f;
        reverb.Process(second, format.BlockFrames);

        Assert(first.SequenceEqual(second), "Reverb output changed after reset with identical input.");
        Assert(first.All(float.IsFinite), "Reverb produced a non-finite sample.");
    }

    private static void LinearResamplerReturnsExpectedFrameCount()
    {
        var format = new AudioFormat(48_000, 1, 128);
        RenderedSound source = OfflineRenderer.Render(new OscillatorNode(), format, 0.25);
        RenderedSound result = LinearResampler.Resample(source, 24_000);
        Assert(result.FrameCount == 6_000, $"Expected 6,000 frames, got {result.FrameCount}.");
        Assert(result.Format.SampleRate == 24_000, "Target sample rate was not applied.");
    }

    private static void WindowedSincResamplerStaysFinite()
    {
        var format = new AudioFormat(44_100, 2, 128);
        RenderedSound source = OfflineRenderer.Render(
            new OscillatorNode(Waveform.Saw, 5_000, 0.5f),
            format,
            0.05);
        RenderedSound result = WindowedSincResampler.Resample(source, 48_000, 16);
        Assert(result.Samples.All(float.IsFinite), "Windowed-sinc resampler produced a non-finite value.");
    }

    private static void SpectrumAnalyzerFindsKnownSineBin()
    {
        var format = new AudioFormat(8_192, 1, 1_024);
        const int expectedBin = 64;
        float frequency = expectedBin * format.SampleRate / 1_024f;
        RenderedSound sound = OfflineRenderer.Render(
            new OscillatorNode(Waveform.Sine, frequency, 0.8f),
            format,
            1_024.0 / format.SampleRate);
        var analyzer = new SpectrumAnalyzer();
        analyzer.Prepare(format, 1_024);
        analyzer.Analyze(sound.AsReadOnlySpan(), sound.FrameCount);

        ReadOnlySpan<float> magnitudes = analyzer.Magnitudes;
        int strongestBin = 1;
        for (int bin = 2; bin < magnitudes.Length; bin++)
        {
            if (magnitudes[bin] > magnitudes[strongestBin])
            {
                strongestBin = bin;
            }
        }

        Assert(Math.Abs(strongestBin - expectedBin) <= 1,
            $"Expected spectrum peak near bin {expectedBin}, got {strongestBin}.");
    }

    private static void AudioAnalyzerReportsExpectedMetrics()
    {
        float[] samples = [1f, -1f, 0.5f, -0.5f];
        AnalysisSnapshot snapshot = AudioAnalyzer.Analyze(samples, 4, 1);
        Assert(MathF.Abs(snapshot.Peak - 1f) < 0.0001f, "Peak analysis was incorrect.");
        Assert(snapshot.ClippedSampleCount == 2, "Clipping count was incorrect.");
        Assert(snapshot.ZeroCrossingRate > 0.9f, "Zero-crossing rate was unexpectedly low.");
    }

    private static void ProcessorNodeStreamingMatchesOffline()
    {
        var format = new AudioFormat(48_000, 2, 128);
        const double duration = 0.1;
        int frames = format.FramesFromSeconds(duration);
        RenderedSound offline = OfflineRenderer.Render(CreateProcessedSaw(), format, duration);
        var stream = new ProceduralAudioStream(CreateProcessedSaw(), format);
        float[] streamed = new float[frames * format.Channels];
        int framePosition = 0;

        while (framePosition < frames)
        {
            int block = Math.Min(format.BlockFrames, frames - framePosition);
            int sampleOffset = framePosition * format.Channels;
            stream.Read(streamed.AsSpan(sampleOffset, block * format.Channels), block);
            framePosition += block;
        }

        Assert(offline.Samples.SequenceEqual(streamed), "DSP streaming output differed from offline output.");
    }

    private static void SampleAndHoldIsDeterministic()
    {
        var first = new SampleAndHold(20, 991);
        var second = new SampleAndHold(20, 991);
        first.Prepare(48_000);
        second.Prepare(48_000);

        for (int i = 0; i < 10_000; i++)
        {
            Assert(first.NextValue() == second.NextValue(), "Identically seeded sample-and-hold sources diverged.");
        }
    }

    private static void ChannelConversionProducesExpectedShape()
    {
        var format = new AudioFormat(8_000, 1, 64);
        var source = new RenderedSound(format, [0.25f, -0.5f]);
        RenderedSound stereo = ChannelConverter.Convert(source, 2);
        Assert(stereo.Samples.SequenceEqual(new[] { 0.25f, 0.25f, -0.5f, -0.5f }),
            "Mono-to-stereo conversion was incorrect.");
    }


    private static void LookAheadLimiterReportsLatencyAndLimitsPeak()
    {
        var format = new AudioFormat(8_000, 1, 128);
        var limiter = new LookAheadLimiterProcessor(10.0);
        limiter.CeilingDecibels.SetValue(-6f);
        limiter.Prepare(format);
        Assert(limiter.LatencyFrames == 80, $"Expected 80 frames of latency, got {limiter.LatencyFrames}.");

        float[] block = new float[format.BlockFrames];
        block[0] = 2f;
        limiter.Process(block, format.BlockFrames);
        float ceiling = AudioMath.DecibelsToLinear(-6f);
        Assert(MathF.Abs(block[80]) <= ceiling + 0.0001f, "Look-ahead limiter did not constrain the delayed peak.");
    }

    private static void MultiTapDelayProducesConfiguredTap()
    {
        var format = new AudioFormat(8_000, 1, 128);
        var delay = new MultiTapDelayProcessor(1.0).AddTap(5f, 0.5f);
        delay.Wet.SetValue(1f);
        delay.Dry.SetValue(0f);
        delay.Feedback.SetValue(0f);
        delay.Prepare(format);
        float[] block = new float[format.BlockFrames];
        block[0] = 1f;
        delay.Process(block, format.BlockFrames);
        Assert(MathF.Abs(block[40] - 0.5f) < 0.0001f, $"Expected a 0.5 tap at frame 40, got {block[40]}.");
    }

    private static void AdditionalDynamicsStayFinite()
    {
        var format = new AudioFormat(48_000, 2, 128);
        float[] source = CreateSineBlock(format, 440f, 0.7f);
        IAudioProcessor[] processors =
        [
            new ExpanderProcessor(),
            new TransientShaperProcessor(),
            new NoiseGateProcessor()
        ];

        foreach (IAudioProcessor processor in processors)
        {
            float[] block = (float[])source.Clone();
            processor.Prepare(format);
            for (int i = 0; i < 16; i++)
            {
                processor.Process(block, format.BlockFrames);
            }

            Assert(block.All(float.IsFinite), $"{processor.GetType().Name} produced a non-finite sample.");
        }
    }

    private static void MeteringProcessorPublishesSnapshot()
    {
        var format = new AudioFormat(8_000, 2, 64);
        var meter = new MeteringProcessor();
        meter.Prepare(format);
        float[] block = Enumerable.Repeat(0.5f, format.SamplesPerBlock).ToArray();
        meter.Process(block, format.BlockFrames);
        AnalysisSnapshot snapshot = meter.GetSnapshot();
        Assert(MathF.Abs(snapshot.Peak - 0.5f) < 0.0001f, "Metering peak was incorrect.");
        Assert(MathF.Abs(snapshot.Rms - 0.5f) < 0.0001f, "Metering RMS was incorrect.");
    }

    private static void PreparedProcessingDoesNotAllocate()
    {
        var format = new AudioFormat(48_000, 2, 128);
        var processor = new BiquadFilterProcessor(BiquadFilterType.LowPass);
        processor.Prepare(format);
        float[] block = CreateSineBlock(format, 440f, 0.5f);

        for (int i = 0; i < 32; i++)
        {
            processor.Process(block, format.BlockFrames);
        }

        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 1_000; i++)
        {
            processor.Process(block, format.BlockFrames);
        }

        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert(allocated == 0, $"Prepared processor allocated {allocated} bytes.");
    }

    private static IAudioNode CreateProcessedSaw()
    {
        var filter = new BiquadFilterProcessor(BiquadFilterType.LowPass);
        filter.Frequency.SetValue(3_200f);
        filter.Q.SetValue(0.8f);
        var saturation = new WaveshaperProcessor(WaveshaperMode.SoftClip);
        saturation.DriveDecibels.SetValue(3f);
        saturation.Mix.SetValue(0.25f);
        return new ProcessorNode(
            new OscillatorNode(Waveform.Saw, 220, 0.5f),
            filter,
            saturation);
    }

    private static float[] CreateSineBlock(AudioFormat format, float frequency, float amplitude)
    {
        float[] block = new float[format.SamplesPerBlock];
        for (int frame = 0; frame < format.BlockFrames; frame++)
        {
            float value = MathF.Sin(MathF.Tau * frequency * frame / format.SampleRate) * amplitude;
            for (int channel = 0; channel < format.Channels; channel++)
            {
                block[(frame * format.Channels) + channel] = value;
            }
        }

        return block;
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
