using Playroma.Sound.Core.Audio;
using Playroma.Sound.Core.Rendering;
using Playroma.Sound.Graph.BuiltIns;
using Playroma.Sound.Graph.Compilation;
using Playroma.Sound.Graph.Definitions;
using Playroma.Sound.Graph.Examples;
using Playroma.Sound.Graph.Registry;
using Playroma.Sound.Graph.Runtime;
using Playroma.Sound.Graph.Serialization;
using Playroma.Sound.Graph.Utility;
using Playroma.Sound.Graph.Validation;

var tests = new (string Name, Action Run)[]
{
    ("JSON round trip", JsonRoundTrip),
    ("Version migration", VersionMigration),
    ("Unknown node validation", UnknownNodeValidation),
    ("Cycle validation", CycleValidation),
    ("Deterministic rendering", DeterministicRendering),
    ("Variation seed changes noise", VariationChangesNoise),
    ("Sample-accurate parameter event", SampleAccurateParameterEvent),
    ("Macro mapping", MacroMapping),
    ("Buffer reuse", BufferReuse),
    ("Parallel latency compensation", ParallelLatencyCompensation),
    ("Tail completion", TailCompletion),
    ("All built-in factories prepare", AllBuiltInFactoriesPrepare),
    ("Deterministic seed independence", DeterministicSeedIndependence),
    ("Prepared processing allocation", PreparedProcessingAllocation),
    ("Bypassed processor rewires signal", BypassedProcessor),
    ("Editor metadata round trip", EditorMetadataRoundTrip),
    ("Gesture oscillator renders finite contour", GestureOscillatorRendersFiniteContour)
};

int failures = 0;
foreach ((string name, Action run) in tests)
{
    try
    {
        run();
        Console.WriteLine($"PASS  {name}");
    }
    catch (Exception exception)
    {
        failures++;
        Console.Error.WriteLine($"FAIL  {name}: {exception.Message}");
    }
}

if (failures > 0)
{
    Console.Error.WriteLine($"{failures} graph self-test(s) failed.");
    Environment.Exit(1);
}

Console.WriteLine($"All {tests.Length} graph self-tests passed.");

static GraphNodeRegistry Registry() => BuiltInGraphRegistry.CreateDefault();
static AudioFormat Format() => new(48_000, 2, 256);

static void JsonRoundTrip()
{
    var serializer = new SoundGraphSerializer();
    SoundGraphDefinition original = GraphExamples.CreateLayeredImpact(77);
    string json = serializer.Serialize(original);
    SoundGraphDefinition restored = serializer.Load(json);
    Assert(restored.Id == original.Id, "Graph ID changed during serialization.");
    Assert(restored.Nodes.Count == original.Nodes.Count, "Node count changed during serialization.");
    Assert(restored.Connections.Count == original.Connections.Count, "Connection count changed during serialization.");
    Assert(restored.Macros.Count == original.Macros.Count, "Macro count changed during serialization.");
    Assert(restored.Nodes[0].Parameters["frequencyHz"].AsDouble() == 82, "Numeric graph parameter was not preserved.");
}

static void VersionMigration()
{
    const string json = """
    {
      "formatVersion": 1,
      "id": "legacy",
      "masterOutput": "output",
      "nodes": [
        { "id": "source", "typeId": "core.silence", "schemaVersion": 1, "parameters": {} },
        { "id": "output", "typeId": "core.output", "schemaVersion": 1, "parameters": {} }
      ],
      "connections": [
        { "fromNodeId": "source", "fromPortId": "out", "toNodeId": "output", "toPortId": "in" }
      ],
      "macros": []
    }
    """;
    SoundGraphDefinition migrated = new SoundGraphSerializer().Load(json);
    Assert(migrated.FormatVersion == SoundGraphDefinition.CurrentFormatVersion, "Migration did not update the format version.");
    Assert(migrated.Output.NodeId == "output", "Migration did not create the output definition.");
}

static void UnknownNodeValidation()
{
    SoundGraphDefinition graph = SimpleGraph("missing.plugin");
    GraphValidationReport report = new GraphValidator(Registry()).Validate(graph);
    Assert(report.HasErrors, "Unknown node type should fail validation.");
    Assert(report.Diagnostics.Any(item => item.Code == "UNKNOWN_NODE_TYPE"), "Unknown node diagnostic was not returned.");
}

static void CycleValidation()
{
    var graph = new SoundGraphDefinition
    {
        Id = "cycle",
        Output = new GraphOutputDefinition { NodeId = "output" },
        Nodes =
        [
            Node("a", "core.gain", ("gain", 1)),
            Node("b", "core.gain", ("gain", 1)),
            Node("output", "core.output")
        ],
        Connections =
        [
            Link("a", "b"),
            Link("b", "a"),
            Link("b", "output")
        ]
    };

    GraphValidationReport report = new GraphValidator(Registry()).Validate(graph);
    Assert(report.Diagnostics.Any(item => item.Code == "GRAPH_CYCLE"), "Cycle was not diagnosed.");
}

static void DeterministicRendering()
{
    AudioFormat format = Format();
    var compiler = new SoundGraphCompiler(Registry());
    SoundGraphDefinition definition = GraphExamples.CreateLayeredImpact(1234);
    float[] first = OfflineRenderer.RenderUntilComplete(compiler.Compile(definition, format), format, 12).Samples;
    float[] second = OfflineRenderer.RenderUntilComplete(compiler.Compile(definition, format), format, 12).Samples;
    Assert(first.AsSpan().SequenceEqual(second), "Equal graph seeds did not render identical samples.");
}

static void VariationChangesNoise()
{
    AudioFormat format = Format();
    var graph = new SoundGraphDefinition
    {
        Id = "variation",
        RootSeed = 991,
        Output = new GraphOutputDefinition { NodeId = "output" },
        Nodes =
        [
            Node("noise", "core.noise", ("color", "white"), ("durationSeconds", 0.05), ("amplitude", 0.5)),
            Node("output", "core.output")
        ],
        Connections = [Link("noise", "output")]
    };
    var compiler = new SoundGraphCompiler(Registry());
    float[] first = OfflineRenderer.RenderUntilComplete(
        compiler.Compile(graph, format, new GraphCompileOptions { VariationIndex = 0 }), format, 2).Samples;
    float[] second = OfflineRenderer.RenderUntilComplete(
        compiler.Compile(graph, format, new GraphCompileOptions { VariationIndex = 1 }), format, 2).Samples;
    Assert(!first.AsSpan().SequenceEqual(second), "Variation index did not change a derived random stream.");
}

static void SampleAccurateParameterEvent()
{
    AudioFormat format = new(48_000, 1, 256);
    SoundGraphDefinition definition = InfiniteGainGraph();
    CompiledSoundGraph graph = new SoundGraphCompiler(Registry()).Compile(definition, format);
    graph.Prepare(format);
    Assert(graph.TryScheduleParameter("node:gain/parameter:gain", 1f, 64), "Parameter event could not be scheduled.");
    float[] block = new float[128];
    graph.Process(block, 128);
    Assert(AllZero(block.AsSpan(0, 64)), "Gain changed before its scheduled sample frame.");
    Assert(AnyNonZero(block.AsSpan(64)), "Gain event did not affect samples after its scheduled frame.");
}

static void MacroMapping()
{
    AudioFormat format = new(48_000, 1, 256);
    SoundGraphDefinition definition = InfiniteGainGraph();
    definition.Macros.Add(new MacroDefinition
    {
        Id = "level",
        DisplayName = "Level",
        Minimum = 0,
        Maximum = 1,
        DefaultValue = 0,
        Bindings =
        [
            new MacroBinding
            {
                TargetPath = "node:gain/parameter:gain",
                InputMinimum = 0,
                InputMaximum = 1,
                OutputMinimum = 0,
                OutputMaximum = 2,
                Curve = MacroMappingCurve.Linear
            }
        ]
    });

    CompiledSoundGraph graph = new SoundGraphCompiler(Registry()).Compile(definition, format);
    graph.Prepare(format);
    Assert(graph.TryScheduleMacro("level", 0.5f, 32), "Macro event could not be scheduled.");
    float[] block = new float[96];
    graph.Process(block, 96);
    Assert(AllZero(block.AsSpan(0, 32)), "Macro default did not silence the initial range.");
    Assert(AnyNonZero(block.AsSpan(32)), "Macro did not update its target parameter.");
}

static void BufferReuse()
{
    SoundGraphDefinition graph = InfiniteGainGraph();
    string previous = "gain";
    for (int i = 0; i < 12; i++)
    {
        string id = $"extra-{i}";
        graph.Nodes.Insert(graph.Nodes.Count - 1, Node(id, "core.gain", ("gain", 1)));
        graph.Connections.RemoveAll(connection => connection.ToNodeId == "output");
        graph.Connections.Add(Link(previous, id));
        graph.Connections.Add(Link(id, "output"));
        previous = id;
    }

    CompiledSoundGraph compiled = new SoundGraphCompiler(Registry()).Compile(graph, Format());
    Assert(compiled.BufferSlotCount < compiled.NodeInfos.Count, "Buffer planner did not reuse non-overlapping intermediate buffers.");
}

static void ParallelLatencyCompensation()
{
    AudioFormat format = new(48_000, 1, 512);
    var graph = new SoundGraphDefinition
    {
        Id = "latency",
        Output = new GraphOutputDefinition { NodeId = "output", EnableLatencyCompensation = true, MaximumTailSeconds = 2 },
        Nodes =
        [
            Node("impulse", "core.impulse", ("amplitude", 1)),
            Node("lookahead", "dsp.lookahead-limiter", ("lookAheadMilliseconds", 5), ("ceilingDecibels", 0)),
            Node("mix", "core.mixer", ("gain", 1)),
            Node("output", "core.output")
        ],
        Connections =
        [
            Link("impulse", "mix"),
            Link("impulse", "lookahead"),
            Link("lookahead", "mix"),
            Link("mix", "output")
        ]
    };

    CompiledSoundGraph compiled = new SoundGraphCompiler(Registry()).Compile(graph, format);
    Assert(compiled.TotalLatencyFrames == 240, "Unexpected look-ahead path latency.");
    RenderedSound rendered = OfflineRenderer.RenderUntilComplete(compiled, format, 2);
    int firstNonZero = Array.FindIndex(rendered.Samples, value => MathF.Abs(value) > 0.001f);
    Assert(firstNonZero == 240, $"Parallel paths were not aligned at the longest latency. Found {firstNonZero}.");
    Assert(rendered.Samples[firstNonZero] > 1.5f, "Compensated paths did not sum at the aligned impulse.");
}

static void TailCompletion()
{
    AudioFormat format = Format();
    CompiledSoundGraph graph = new SoundGraphCompiler(Registry()).Compile(GraphExamples.CreateLayeredImpact(), format);
    RenderedSound sound = OfflineRenderer.RenderUntilComplete(graph, format, 12);
    Assert(graph.IsComplete, "Graph did not enter Complete state.");
    Assert(sound.Duration.TotalSeconds > 3, "Declared processor tail was not rendered.");
    Assert(sound.Duration.TotalSeconds < 9, "Tail limit was not respected.");
}

static void AllBuiltInFactoriesPrepare()
{
    AudioFormat format = Format();
    GraphNodeRegistry registry = Registry();
    var compiler = new SoundGraphCompiler(registry);

    foreach (NodeTypeDescriptor descriptor in registry.Descriptors.OrderBy(item => item.TypeId, StringComparer.Ordinal))
    {
        if (descriptor.Category == GraphNodeCategory.Output)
        {
            continue;
        }

        var graph = new SoundGraphDefinition
        {
            Id = $"factory-test.{descriptor.TypeId}",
            Output = new GraphOutputDefinition { NodeId = "output", MaximumTailSeconds = 1 },
            Nodes = [Node("target", descriptor.TypeId), Node("output", "core.output")]
        };

        if (descriptor.Category == GraphNodeCategory.Generator)
        {
            graph.Connections.Add(Link("target", "output"));
        }
        else
        {
            graph.Nodes.Insert(0, Node("source", "core.impulse", ("amplitude", 0.25)));
            graph.Connections.Add(Link("source", "target"));
            graph.Connections.Add(Link("target", "output"));
        }

        CompiledSoundGraph compiled = compiler.Compile(graph, format);
        compiled.Prepare(format);
        float[] block = new float[format.SamplesPerBlock];
        compiled.Process(block, format.BlockFrames);
        Assert(block.All(float.IsFinite), $"Built-in node '{descriptor.TypeId}' produced a non-finite sample.");
    }
}

static void DeterministicSeedIndependence()
{
    ulong first = DeterministicSeed.Derive(10, "node-a", 0, "noise");
    ulong second = DeterministicSeed.Derive(10, "node-b", 0, "noise");
    ulong reordered = DeterministicSeed.Derive(10, "node-a", 0, "noise");
    Assert(first != second, "Different stable node IDs produced the same derived seed.");
    Assert(first == reordered, "Seed derivation depends on execution order or mutable state.");
}

static void PreparedProcessingAllocation()
{
    AudioFormat format = Format();
    CompiledSoundGraph graph = new SoundGraphCompiler(Registry()).Compile(GraphExamples.CreateEngineDrone(), format);
    graph.Prepare(format);
    float[] block = new float[format.SamplesPerBlock];
    for (int i = 0; i < 16; i++)
    {
        graph.Process(block, format.BlockFrames);
    }

    long before = GC.GetAllocatedBytesForCurrentThread();
    for (int i = 0; i < 128; i++)
    {
        graph.Process(block, format.BlockFrames);
    }
    long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
    Assert(allocated == 0, $"Prepared graph processing allocated {allocated} bytes.");
}


static void BypassedProcessor()
{
    SoundGraphDefinition graph = InfiniteGainGraph();
    NodeDefinition gain = graph.Nodes.Single(node => node.Id == "gain");
    gain.Editor = new NodeEditorMetadata { Bypassed = true };
    gain.Parameters["gain"] = 0;
    CompiledSoundGraph compiled = new SoundGraphCompiler(Registry()).Compile(graph, Format());
    float[] block = new float[Format().SamplesPerBlock];
    compiled.Process(block, Format().BlockFrames);
    Assert(AnyNonZero(block), "A bypassed zero-gain processor should pass the source signal.");
    Assert(compiled.NodeInfos.All(info => info.NodeId != "gain"), "Bypassed processor should not be present in the execution plan.");
}

static void EditorMetadataRoundTrip()
{
    SoundGraphDefinition graph = SimpleGraph("core.silence");
    graph.Editor.Zoom = 1.4f;
    graph.Editor.Groups.Add(new GraphGroupDefinition { Id = "group", Title = "Sources", X = 10, Y = 20 });
    graph.Editor.Comments.Add(new GraphCommentDefinition { Id = "note", Text = "Keep this quiet", X = 30, Y = 40 });
    graph.Nodes[0].Editor = new NodeEditorMetadata { X = 50, Y = 60, Bypassed = true };
    var serializer = new SoundGraphSerializer();
    SoundGraphDefinition restored = serializer.Load(serializer.Serialize(graph));
    Assert(restored.Editor.Groups.Count == 1 && restored.Editor.Comments.Count == 1, "Graph groups and comments were not serialized.");
    Assert(restored.Nodes[0].Editor?.Bypassed == true, "Node bypass metadata was not serialized.");
}

static SoundGraphDefinition InfiniteGainGraph()
{
    return new SoundGraphDefinition
    {
        Id = "gain-event",
        Output = new GraphOutputDefinition { NodeId = "output" },
        Nodes =
        [
            Node("tone", "core.oscillator", ("waveform", "sine"), ("frequencyHz", 440), ("amplitude", 0.5)),
            Node("gain", "core.gain", ("gain", 0)),
            Node("output", "core.output")
        ],
        Connections = [Link("tone", "gain"), Link("gain", "output")]
    };
}

static SoundGraphDefinition SimpleGraph(string sourceType)
{
    return new SoundGraphDefinition
    {
        Id = "simple",
        Output = new GraphOutputDefinition { NodeId = "output" },
        Nodes = [Node("source", sourceType), Node("output", "core.output")],
        Connections = [Link("source", "output")]
    };
}

static NodeDefinition Node(string id, string typeId, params (string Id, GraphValue Value)[] values)
{
    var node = new NodeDefinition { Id = id, TypeId = typeId };
    foreach ((string key, GraphValue value) in values)
    {
        node.Parameters[key] = value;
    }
    return node;
}

static ConnectionDefinition Link(string from, string to) => new() { FromNodeId = from, ToNodeId = to };

static bool AllZero(ReadOnlySpan<float> samples)
{
    foreach (float sample in samples)
    {
        if (sample != 0f)
        {
            return false;
        }
    }

    return true;
}

static bool AnyNonZero(ReadOnlySpan<float> samples)
{
    foreach (float sample in samples)
    {
        if (MathF.Abs(sample) > 0.001f)
        {
            return true;
        }
    }

    return false;
}

static void GestureOscillatorRendersFiniteContour()
{
    var graph = new SoundGraphDefinition
    {
        Id = "gesture-test",
        Output = new GraphOutputDefinition { NodeId = "output", MaximumTailSeconds = 1 },
        Nodes =
        [
            Node("gesture", "core.gesture-oscillator",
                ("rootFrequencyHz", 220), ("amplitude", .3), ("waveform", "Triangle"),
                ("durationSeconds", .35), ("attackSeconds", .002), ("releaseSeconds", .04),
                ("pitchContour", "0:-12:EaseOut;0.3:0:SmoothStep;0.72:7:SmoothStep;1:-5:EaseIn"),
                ("amplitudeContour", "0:0:EaseOut;0.08:1:SmoothStep;0.8:.7:SmoothStep;1:0:EaseIn"),
                ("vibratoDepthSemitones", .25), ("vibratoRateHz", 6),
                ("driftDepthSemitones", .12), ("driftRateHz", 1.2)),
            Node("output", "core.output")
        ],
        Connections = [Link("gesture", "output")]
    };
    var format = new AudioFormat(48_000, 1, 256);
    RenderedSound rendered = OfflineRenderer.RenderUntilComplete(new SoundGraphCompiler(Registry()).Compile(graph, format), format, 2);
    Assert(rendered.Duration.TotalSeconds >= .34 && rendered.Duration.TotalSeconds < .5, "Gesture oscillator duration was not finite or accurate.");
    Assert(rendered.Samples.Any(sample => Math.Abs(sample) > .01f), "Gesture oscillator rendered silence.");
    Assert(rendered.Samples.All(float.IsFinite), "Gesture oscillator rendered invalid samples.");
}

static void Assert(bool condition, string message)
{
    if (!condition)
    {
        throw new InvalidOperationException(message);
    }
}
