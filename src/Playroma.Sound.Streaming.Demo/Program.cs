using Playroma.Sound.Core.Audio;
using Playroma.Sound.Core.IO;
using Playroma.Sound.Streaming.Assets;
using Playroma.Sound.Streaming.Compilation;
using Playroma.Sound.Streaming.Generators;
using Playroma.Sound.Streaming.Runtime;
using Playroma.Sound.Streaming.Serialization;
using Playroma.Sound.Streaming.Snapshots;

string outputDirectory = args.Length > 0 ? args[0] : Path.Combine(Environment.CurrentDirectory, "GeneratedStreaming");
Directory.CreateDirectory(outputDirectory);
var format = new AudioFormat(48_000, 2, 512);
var serializer = new SoundSceneSerializer();
var snapshotSerializer = new SoundSceneSnapshotSerializer();

IStreamingSceneGenerator[] generators =
[
    new StormSceneGenerator(),
    new EngineSceneGenerator(),
    new SpaceshipInteriorGenerator(),
    new HauntedAmbienceGenerator()
];

foreach (IStreamingSceneGenerator generator in generators)
{
    GeneratedSoundScene generated = generator.Generate(
        new StreamingSceneDescription { Intensity = 0.65f, Activity = 0.7f },
        new StreamingSceneGenerationContext
        {
            RootSeed = 9_281,
            SceneId = generator.Id.Replace("playroma.", string.Empty, StringComparison.Ordinal),
            DisplayName = generator.DisplayName
        });

    serializer.Save(Path.Combine(outputDirectory, $"{generated.Scene.Id}.playstream"), generated.Scene);
    PreparedSoundScene prepared = new SoundSceneCompiler().Compile(
        generated.Scene,
        format,
        new InMemorySoundAssetResolver(generated.Assets));
    using StreamingSceneInstance instance = prepared.CreateInstance();
    instance.Start();
    if (generator is EngineSceneGenerator)
    {
        instance.TryTrigger("engine.start");
        instance.TrySetParameter("intensity", 0.72f);
    }
    else
    {
        instance.TrySetParameter("intensity", 0.68f);
        instance.TrySetParameter("activity", 0.75f);
    }

    const int seconds = 12;
    float[] samples = new float[seconds * format.SampleRate * format.Channels];
    int renderedFrames = 0;
    bool engineDamageTriggered = false;
    while (renderedFrames < seconds * format.SampleRate)
    {
        int frames = Math.Min(format.BlockFrames, (seconds * format.SampleRate) - renderedFrames);
        instance.Render(samples.AsSpan(renderedFrames * format.Channels, frames * format.Channels), frames);
        renderedFrames += frames;
        if (generator is EngineSceneGenerator && !engineDamageTriggered && renderedFrames >= format.SampleRate * 6)
        {
            instance.TryTrigger("engine.damage");
            instance.TrySetParameter("activity", 1f);
            engineDamageTriggered = true;
        }
    }

    WavWriter.Write(Path.Combine(outputDirectory, $"{generated.Scene.Id}.wav"), new RenderedSound(format, samples));
    SoundSceneSnapshot snapshot = instance.CaptureSnapshot();
    File.WriteAllText(Path.Combine(outputDirectory, $"{generated.Scene.Id}.snapshot.json"), snapshotSerializer.Serialize(snapshot));
    Console.WriteLine($"Rendered {generated.Scene.DisplayName}: voices={instance.Telemetry.StartedVoices}, peakRender={instance.Telemetry.PeakRenderMilliseconds:F3} ms");
}
