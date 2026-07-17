using Playroma.Sound.Core.Audio;
using Playroma.Sound.Core.Generation;
using Playroma.Sound.Core.IO;
using Playroma.Sound.Core.Nodes;
using Playroma.Sound.Core.Rendering;
using Playroma.Sound.Dsp.Analysis;
using Playroma.Sound.Dsp.Delay;
using Playroma.Sound.Dsp.Distortion;
using Playroma.Sound.Dsp.Dynamics;
using Playroma.Sound.Dsp.Filters;
using Playroma.Sound.Dsp.Processing;
using Playroma.Sound.Dsp.Reverb;

namespace Playroma.Sound.Dsp.Demo;

internal static class Program
{
    private static int Main(string[] args)
    {
        string outputDirectory = args.Length > 0
            ? Path.GetFullPath(args[0])
            : Path.GetFullPath(Path.Combine(Environment.CurrentDirectory, "GeneratedDsp"));
        Directory.CreateDirectory(outputDirectory);

        var format = new AudioFormat(48_000, 2, 512);

        RenderAndWrite(
            "filtered-impact.wav",
            new ProcessorNode(
                SoundRecipes.CreateImpact(4001),
                ConfigureImpactFilter(),
                ConfigureImpactSaturation(),
                ConfigureImpactLimiter()),
            format,
            1.2,
            outputDirectory);

        RenderAndWrite(
            "chorused-engine.wav",
            new ProcessorNode(
                SoundRecipes.CreateEngineDrone(7788),
                ConfigureEngineFilter(),
                ConfigureChorus(),
                ConfigureEngineCompressor()),
            format,
            8.0,
            outputDirectory);

        RenderAndWrite(
            "reverberant-ui.wav",
            new ProcessorNode(
                SoundRecipes.CreateUiConfirm(),
                ConfigureUiDelay(),
                ConfigureUiReverb(),
                ConfigureImpactLimiter()),
            format,
            3.0,
            outputDirectory);

        RenderAndWrite(
            "retro-crusher.wav",
            new ProcessorNode(
                new MixerNode()
                    .Add(new OscillatorNode(Waveform.Square, 110, 0.35f))
                    .Add(new OscillatorNode(Waveform.Saw, 220, 0.18f)),
                ConfigureCrusher(),
                ConfigureImpactFilter(),
                ConfigureImpactLimiter()),
            format,
            4.0,
            outputDirectory);

        Console.WriteLine($"Generated DSP examples in: {outputDirectory}");
        return 0;
    }

    private static void RenderAndWrite(
        string fileName,
        IAudioNode root,
        AudioFormat format,
        double durationSeconds,
        string outputDirectory)
    {
        RenderedSound rendered = OfflineRenderer.Render(root, format, durationSeconds);
        AudioMath.NormalizePeak(rendered.AsSpan(), 0.95f);
        string path = Path.Combine(outputDirectory, fileName);
        WavWriter.Write(path, rendered, WavEncoding.Pcm24);
        AnalysisSnapshot analysis = AudioAnalyzer.Analyze(
            rendered.AsReadOnlySpan(),
            rendered.FrameCount,
            rendered.Format.Channels);
        Console.WriteLine(
            $"{fileName,-24} peak={analysis.Peak:0.000} rms={analysis.Rms:0.000} crest={analysis.CrestFactor:0.00}");
    }

    private static BiquadFilterProcessor ConfigureImpactFilter()
    {
        var filter = new BiquadFilterProcessor(BiquadFilterType.LowPass);
        filter.Frequency.SetValue(4_800f);
        filter.Q.SetValue(0.9f);
        return filter;
    }

    private static OversampledWaveshaperProcessor ConfigureImpactSaturation()
    {
        var processor = new OversampledWaveshaperProcessor(
            WaveshaperMode.HyperbolicTangent,
            OversamplingFactor.X4);
        processor.DriveDecibels.SetValue(8f);
        processor.Mix.SetValue(0.55f);
        processor.OutputDecibels.SetValue(-3f);
        return processor;
    }

    private static LimiterProcessor ConfigureImpactLimiter()
    {
        var limiter = new LimiterProcessor();
        limiter.CeilingDecibels.SetValue(-0.8f);
        limiter.ReleaseMilliseconds.SetValue(80f);
        return limiter;
    }

    private static StateVariableFilterProcessor ConfigureEngineFilter()
    {
        var filter = new StateVariableFilterProcessor(StateVariableFilterMode.LowPass);
        filter.Frequency.SetValue(1_200f);
        filter.Resonance.SetValue(0.8f);
        filter.Drive.SetValue(0.4f);
        return filter;
    }

    private static ModulatedDelayProcessor ConfigureChorus()
    {
        var chorus = new ModulatedDelayProcessor();
        chorus.BaseDelayMilliseconds.SetValue(14f);
        chorus.DepthMilliseconds.SetValue(6f);
        chorus.RateHz.SetValue(0.22f);
        chorus.Feedback.SetValue(0.08f);
        chorus.Wet.SetValue(0.45f);
        return chorus;
    }

    private static CompressorProcessor ConfigureEngineCompressor()
    {
        var compressor = new CompressorProcessor();
        compressor.ThresholdDecibels.SetValue(-24f);
        compressor.Ratio.SetValue(3f);
        compressor.AttackMilliseconds.SetValue(25f);
        compressor.ReleaseMilliseconds.SetValue(220f);
        compressor.MakeupGainDecibels.SetValue(4f);
        return compressor;
    }

    private static DelayProcessor ConfigureUiDelay()
    {
        var delay = new DelayProcessor(2.0);
        delay.DelayMilliseconds.SetValue(115f);
        delay.Feedback.SetValue(0.28f);
        delay.Wet.SetValue(0.22f);
        return delay;
    }

    private static AlgorithmicReverbProcessor ConfigureUiReverb()
    {
        var reverb = new AlgorithmicReverbProcessor();
        reverb.PreDelayMilliseconds.SetValue(8f);
        reverb.RoomSize.SetValue(0.72f);
        reverb.Damping.SetValue(0.45f);
        reverb.Wet.SetValue(0.34f);
        reverb.Width.SetValue(0.9f);
        return reverb;
    }

    private static BitCrusherProcessor ConfigureCrusher()
    {
        var crusher = new BitCrusherProcessor();
        crusher.BitDepth.SetValue(6f);
        crusher.SampleRateReduction.SetValue(10f);
        crusher.Mix.SetValue(0.85f);
        return crusher;
    }
}
