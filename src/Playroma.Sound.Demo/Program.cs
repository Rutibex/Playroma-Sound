using Playroma.Sound.Core.Audio;
using Playroma.Sound.Core.Generation;
using Playroma.Sound.Core.IO;
using Playroma.Sound.Core.Rendering;

namespace Playroma.Sound.Demo;

internal static class Program
{
    private static int Main(string[] args)
    {
        string outputDirectory = args.Length > 0
            ? Path.GetFullPath(args[0])
            : Path.GetFullPath(Path.Combine(Environment.CurrentDirectory, "Generated"));

        Directory.CreateDirectory(outputDirectory);

        var format = new AudioFormat(sampleRate: 48_000, channels: 2, blockFrames: 512);

        RenderAndWrite(
            Path.Combine(outputDirectory, "ui-confirm.wav"),
            SoundRecipes.CreateUiConfirm(),
            format,
            durationSeconds: 0.25);

        RenderAndWrite(
            Path.Combine(outputDirectory, "impact.wav"),
            SoundRecipes.CreateImpact(seed: 42),
            format,
            durationSeconds: 0.7);

        RenderAndWrite(
            Path.Combine(outputDirectory, "engine-drone.wav"),
            SoundRecipes.CreateEngineDrone(seed: 42),
            format,
            durationSeconds: 8.0);

        Console.WriteLine();
        Console.WriteLine($"Generated Core examples in: {outputDirectory}");
        return 0;
    }

    private static void RenderAndWrite(
        string path,
        Playroma.Sound.Core.Nodes.IAudioNode node,
        AudioFormat format,
        double durationSeconds)
    {
        RenderedSound rendered = OfflineRenderer.Render(node, format, durationSeconds);
        AudioMath.NormalizePeak(rendered.AsSpan(), 0.92f);
        WavWriter.Write(path, rendered, WavEncoding.Pcm16);
        Console.WriteLine($"{Path.GetFileName(path),-20} {rendered.Duration.TotalSeconds,6:0.000}s  {rendered.FrameCount,8:N0} frames");
    }
}
