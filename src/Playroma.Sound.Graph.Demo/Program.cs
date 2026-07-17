using Playroma.Sound.Core.Audio;
using Playroma.Sound.Core.IO;
using Playroma.Sound.Core.Rendering;
using Playroma.Sound.Graph.BuiltIns;
using Playroma.Sound.Graph.Compilation;
using Playroma.Sound.Graph.Examples;
using Playroma.Sound.Graph.Registry;
using Playroma.Sound.Graph.Runtime;
using Playroma.Sound.Graph.Serialization;

string outputDirectory = args.Length > 0
    ? Path.GetFullPath(args[0])
    : Path.Combine(AppContext.BaseDirectory, "Generated");
Directory.CreateDirectory(outputDirectory);

var format = new AudioFormat(48_000, 2, 512);
GraphNodeRegistry registry = BuiltInGraphRegistry.CreateDefault();
var compiler = new SoundGraphCompiler(registry);
var serializer = new SoundGraphSerializer();

var impactDefinition = GraphExamples.CreateLayeredImpact();
string impactDefinitionPath = Path.Combine(outputDirectory, "layered-impact.playsound");
serializer.Save(impactDefinitionPath, impactDefinition);
CompiledSoundGraph impactGraph = compiler.Compile(impactDefinition, format);
RenderedSound impact = OfflineRenderer.RenderUntilComplete(impactGraph, format, 12);
AudioMath.NormalizePeak(impact.AsSpan(), 0.92f);
WavWriter.Write(Path.Combine(outputDirectory, "layered-impact.wav"), impact, WavEncoding.Pcm24);

var engineDefinition = GraphExamples.CreateEngineDrone();
string engineDefinitionPath = Path.Combine(outputDirectory, "engine-drone.playsound");
serializer.Save(engineDefinitionPath, engineDefinition);
CompiledSoundGraph engineGraph = compiler.Compile(engineDefinition, format);
RenderedSound engine = RenderAutomatedEngine(engineGraph, format, 6);
AudioMath.NormalizePeak(engine.AsSpan(), 0.9f);
WavWriter.Write(Path.Combine(outputDirectory, "engine-drone-automated.wav"), engine, WavEncoding.Pcm24);

Console.WriteLine($"Generated graph examples in: {outputDirectory}");
Console.WriteLine($"Impact graph: {impactGraph.NodeInfos.Count} nodes, {impactGraph.BufferSlotCount} reusable buffers, {impactGraph.TotalLatencyFrames} frames latency.");
Console.WriteLine($"Engine graph: {engineGraph.NodeInfos.Count} nodes, {engineGraph.BufferSlotCount} reusable buffers.");

static RenderedSound RenderAutomatedEngine(CompiledSoundGraph graph, AudioFormat format, double seconds)
{
    int totalFrames = format.FramesFromSeconds(seconds);
    float[] samples = new float[checked(totalFrames * format.Channels)];
    graph.Prepare(format);

    graph.TryScheduleMacro("throttle", 0.12f, 0);
    graph.TryScheduleMacro("damage", 0.0f, 0);
    graph.TryScheduleMacro("throttle", 0.72f, format.FramesFromSeconds(1.5));
    graph.TryScheduleMacro("damage", 0.35f, format.FramesFromSeconds(3.0));
    graph.TryScheduleMacro("throttle", 1.0f, format.FramesFromSeconds(4.2));
    graph.TryScheduleMacro("damage", 0.75f, format.FramesFromSeconds(5.0));

    int position = 0;
    while (position < totalFrames)
    {
        int frames = Math.Min(format.BlockFrames, totalFrames - position);
        graph.Process(samples.AsSpan(position * format.Channels, frames * format.Channels), frames);
        position += frames;
    }

    return new RenderedSound(format, samples);
}
