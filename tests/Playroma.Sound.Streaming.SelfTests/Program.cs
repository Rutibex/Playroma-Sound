using System.Numerics;
using Playroma.Sound.Core.Audio;
using Playroma.Sound.Streaming.Assets;
using Playroma.Sound.Streaming.Compilation;
using Playroma.Sound.Streaming.Definitions;
using Playroma.Sound.Streaming.Generators;
using Playroma.Sound.Streaming.Runtime;
using Playroma.Sound.Streaming.Serialization;
using Playroma.Sound.Streaming.Snapshots;
using Playroma.Sound.Streaming.Spatial;
using Playroma.Sound.Streaming.Telemetry;
using Playroma.Sound.Streaming.Validation;
using System.Text.Json.Nodes;

var tests = new (string Name, Action Run)[]
{
    ("Built-in streaming generators validate and compile", BuiltInsValidateAndCompile),
    ("Prepared scenes own immutable copies", PreparedScenesOwnCopies),
    ("Validator aggregates duplicate IDs", ValidatorAggregatesDuplicates),
    ("Streaming render is deterministic", DeterministicRender),
    ("Event scheduling is stable across block sizes", BlockSizeStability),
    ("Voice limits remain bounded", VoiceLimits),
    ("State machine controls layers", StateMachineControlsLayers),
    ("Triggered clusters create scheduled voices", TriggeredClusters),
    ("Game-facing voice handles play, move, and stop", VoiceHandles),
    ("Stop fades active voices and completes", StopFadesVoices),
    ("Acoustic portals attenuate cross-zone sources", AcousticPortals),
    ("Acoustic zones route environment sends", AcousticZoneEnvironmentSend),
    ("Virtual catch-up work is bounded across blocks", VirtualCatchUpIsBounded),
    ("Snapshot restores deterministic graph state", SnapshotRestore),
    ("Snapshot mailbox captures at a block boundary", SnapshotMailbox),
    ("Malformed snapshots are rejected before submission", MalformedSnapshotRejected),
    ("Published telemetry is coherent and detailed", PublishedTelemetry),
    ("Prepared scenes hot-replace through a crossfade host", HotReplacement),
    ("Scene serialization round trips", SerializationRoundTrip),
    ("Scene serializer runs registered migrations", SceneMigration),
    ("Prepared rendering allocates no routine managed memory", AllocationFreeRender),
    ("Long stress render remains finite", StressRender),
    ("Editor preview commands control mix and state", EditorPreviewCommands),
    ("Streaming bus taps receive post-effect buses", StreamingBusTaps)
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
if (failures > 0) Environment.Exit(1);
Console.WriteLine($"All {tests.Length} streaming self-tests passed.");

static GeneratedSoundScene Generate(IStreamingSceneGenerator generator, ulong seed = 1234) => generator.Generate(
    new StreamingSceneDescription { Intensity = 0.6f, Activity = 0.7f },
    new StreamingSceneGenerationContext { RootSeed = seed });

static StreamingSceneInstance Compile(GeneratedSoundScene generated, AudioFormat format, SoundSceneCompileOptions? options = null) =>
    new SoundSceneCompiler().Compile(generated.Scene, format, new InMemorySoundAssetResolver(generated.Assets), options).CreateInstance();

static void BuiltInsValidateAndCompile()
{
    foreach (IStreamingSceneGenerator generator in BuiltInStreamingSceneCatalog.All)
    {
        GeneratedSoundScene generated = Generate(generator);
        SceneValidationReport report = new SoundSceneValidator().Validate(generated.Scene);
        Assert(!report.HasErrors, $"{generator.Id}: {string.Join("; ", report.Diagnostics.Select(item => item.Message))}");
        using StreamingSceneInstance instance = Compile(generated, new AudioFormat(48_000, 2, 256));
        instance.Start();
        float[] block = new float[512];
        instance.Render(block, 256);
        Assert(block.All(float.IsFinite), $"{generator.Id} rendered non-finite samples.");
    }
}

static void PreparedScenesOwnCopies()
{
    GeneratedSoundScene generated = Generate(new WindSceneGenerator(), 6001);
    var format = new AudioFormat(16_000, 2, 128);
    PreparedSoundScene prepared = new SoundSceneCompiler().Compile(
        generated.Scene, format, new InMemorySoundAssetResolver(generated.Assets));
    int originalLayers = generated.Scene.Layers.Count;
    string originalId = generated.Scene.Id;

    generated.Scene.Id = "mutated.after.compile";
    generated.Scene.Layers.Clear();
    generated.Scene.Buses.Clear();
    generated.Assets.Values.First().Nodes.Clear();

    Assert(prepared.Metadata.Id == originalId, "Prepared metadata changed after the source scene was edited.");
    Assert(prepared.Metadata.LayerCount == originalLayers, "Prepared layer metadata changed after the source scene was edited.");
    SoundSceneDefinition editable = prepared.CreateEditableCopy();
    Assert(editable.Id == originalId && editable.Layers.Count == originalLayers, "The prepared editable copy did not preserve the compiled scene.");

    using StreamingSceneInstance instance = prepared.CreateInstance();
    instance.Start();
    float[] block = new float[format.SamplesPerBlock];
    instance.Render(block, format.BlockFrames);
    Assert(block.All(float.IsFinite), "A prepared instance was corrupted by later authoring mutations.");
}


static void ValidatorAggregatesDuplicates()
{
    var scene = new SoundSceneDefinition
    {
        Id = "invalid",
        Buses = [new SoundBusDefinition { Id = "master" }, new SoundBusDefinition { Id = "master" }],
        StateMachines =
        [
            new SceneStateMachineDefinition { Id = "machine", InitialState = "a", States = [new SceneStateDefinition { Id = "a" }] },
            new SceneStateMachineDefinition { Id = "machine", InitialState = "b", States = [new SceneStateDefinition { Id = "b" }] }
        ]
    };
    SceneValidationReport report = new SoundSceneValidator().Validate(scene);
    Assert(report.HasErrors, "Duplicate IDs were not reported as validation errors.");
    Assert(report.Diagnostics.Count(item => item.Severity == SceneDiagnosticSeverity.Error) >= 2, "Validation stopped before aggregating duplicate diagnostics.");
}

static void DeterministicRender()
{
    GeneratedSoundScene generated = Generate(new StormSceneGenerator(), 9988);
    var format = new AudioFormat(24_000, 2, 256);
    using StreamingSceneInstance first = Compile(generated, format);
    using StreamingSceneInstance second = Compile(generated, format);
    first.Start(); second.Start();
    first.TrySetParameter("intensity", 0.82f); second.TrySetParameter("intensity", 0.82f);
    float[] a = Render(first, format.SampleRate * 4);
    float[] b = Render(second, format.SampleRate * 4);
    Assert(a.SequenceEqual(b), "Equal scenes, seeds, and control timelines produced different samples.");
}

static void BlockSizeStability()
{
    GeneratedSoundScene generated = Generate(new FireSceneGenerator(), 7711);
    foreach (SoundBusDefinition bus in generated.Scene.Buses) bus.Effects.Clear();
    generated.Scene.Parameters.ForEach(parameter => parameter.SmoothingSeconds = 0);
    using StreamingSceneInstance small = Compile(generated, new AudioFormat(16_000, 1, 64));
    using StreamingSceneInstance large = Compile(generated, new AudioFormat(16_000, 1, 256));
    small.Start(); large.Start();
    float[] a = Render(small, 16_000 * 3);
    float[] b = Render(large, 16_000 * 3);
    Assert(a.Length == b.Length, "Block-size render lengths differ.");
    float maximum = 0;
    for (int i = 0; i < a.Length; i++) maximum = Math.Max(maximum, Math.Abs(a[i] - b[i]));
    Assert(maximum < 0.00001f, $"Block size changed event timing or synthesis by {maximum}.");
}

static void VoiceLimits()
{
    GeneratedSoundScene generated = Generate(new RainSceneGenerator(), 42);
    generated.Scene.MaximumVoices = 4;
    generated.Scene.Emitters[0].MinimumIntervalSeconds = 0.001;
    generated.Scene.Emitters[0].MaximumIntervalSeconds = 0.003;
    generated.Scene.Emitters[0].MaximumBurstCount = 5;
    generated.Scene.Emitters[0].MaximumConcurrentVoices = 20;
    using StreamingSceneInstance instance = Compile(generated, new AudioFormat(16_000, 2, 128));
    instance.Start();
    _ = Render(instance, 16_000 * 2);
    Assert(instance.Telemetry.ActiveVoices <= 4, "The global voice limit was exceeded.");
    Assert(instance.Telemetry.RejectedVoices + instance.Telemetry.StolenVoices > 0, "The saturation test did not exercise rejection or stealing.");
}

static void StateMachineControlsLayers()
{
    GeneratedSoundScene generated = Generate(new EngineSceneGenerator(), 77);
    using StreamingSceneInstance instance = Compile(generated, new AudioFormat(24_000, 2, 128));
    instance.Start();
    float[] off = Render(instance, 2_400);
    Assert(Peak(off) < 0.0001f, "Engine produced sound while in Off state.");
    instance.TryTrigger("engine.start");
    float[] running = Render(instance, 4_800);
    Assert(Peak(running) > 0.001f, "Engine did not enter Running state.");
    instance.TryTrigger("engine.stop");
    _ = Render(instance, 4_800);
}

static void TriggeredClusters()
{
    GeneratedSoundScene generated = Generate(new WindSceneGenerator(), 11);
    string soundId = generated.Scene.Sounds[1].SoundId;
    generated.Scene.EventClusters.Add(new SoundEventClusterDefinition
    {
        Id = "alarm-sequence",
        Trigger = "alarm",
        Events =
        [
            new SoundClusterEventDefinition { SoundId = soundId, BusId = "events", OffsetSeconds = 0, Gain = 0.8f },
            new SoundClusterEventDefinition { SoundId = soundId, BusId = "events", OffsetSeconds = 0.1, Gain = 0.5f }
        ]
    });
    using StreamingSceneInstance instance = Compile(generated, new AudioFormat(16_000, 2, 128));
    instance.Start();
    instance.TryTrigger("alarm");
    _ = Render(instance, 8_000);
    Assert(instance.Telemetry.StartedVoices >= 3, "The continuous layer plus two cluster events did not start.");
}



static void VoiceHandles()
{
    GeneratedSoundScene generated = Generate(new WindSceneGenerator(), 17);
    generated.Scene.Layers.Clear();
    generated.Scene.Emitters.Clear();
    foreach (SoundBusDefinition bus in generated.Scene.Buses) bus.Effects.Clear();
    using StreamingSceneInstance instance = Compile(generated, new AudioFormat(16_000, 2, 128));
    instance.Start();
    string soundId = generated.Scene.Sounds[1].SoundId;
    bool played = instance.TryPlaySound(
        soundId,
        new VoiceStartOptions(
            "events",
            Gain: 0.8f,
            Pan: -0.4f,
            Priority: 80,
            Spatial: new SoundEmitterState(true, new Vector3(1, 0, 0), Vector3.Zero, 1, 50, 0, 0)),
        out SoundVoiceHandle handle);
    Assert(played && handle.IsValid, "A referenced sound could not be queued through the public voice API.");
    float[] active = Render(instance, 512);
    Assert(Peak(active) > 0.0001f, "The game-facing one-shot voice did not render.");
    Assert(instance.TrySetVoiceSpatialState(handle, new SoundEmitterState(true, new Vector3(-1, 0, 0), Vector3.Zero, 1, 50, 0, 0)), "Voice spatial update could not be queued.");
    Assert(instance.TryStopVoice(handle), "Voice stop could not be queued.");
    _ = Render(instance, 2_048);
    Assert(instance.Telemetry.ActiveVoices == 0, "The stopped one-shot voice remained active.");
}

static void StopFadesVoices()
{
    GeneratedSoundScene generated = Generate(new WindSceneGenerator(), 44);
    generated.Scene.Emitters.Clear();
    foreach (SoundBusDefinition bus in generated.Scene.Buses) bus.Effects.Clear();
    using StreamingSceneInstance instance = Compile(
        generated,
        new AudioFormat(16_000, 1, 128),
        new SoundSceneCompileOptions { VoiceFadeFrames = 256, StopTailSeconds = 0.02 });
    instance.Start();
    float[] before = Render(instance, 2_000);
    Assert(Peak(before) > 0.001f, "The continuous layer did not start before Stop.");
    instance.Stop();
    float[] fade = Render(instance, 512);
    Assert(fade.Any(sample => Math.Abs(sample) > 0.000001f), "Stop cut the active voice immediately instead of fading it.");
    _ = Render(instance, 1_024);
    Assert(!instance.IsRunning, "The scene remained running after its stop fade completed.");
    Assert(instance.Telemetry.ActiveVoices == 0, "Voices remained active after the stop fade completed.");
}

static void AcousticPortals()
{
    GeneratedSoundScene generated = Generate(new WindSceneGenerator(), 19);
    generated.Scene.AcousticZones.Add(new AcousticZoneDefinition { Id = "room-a" });
    generated.Scene.AcousticZones.Add(new AcousticZoneDefinition { Id = "room-b" });
    generated.Scene.AcousticPortals.Add(new AcousticPortalDefinition { Id = "door", ZoneAId = "room-a", ZoneBId = "room-b", Transmission = 0.2f });
    generated.Scene.Layers[0].Spatial.Enabled = true;
    generated.Scene.Layers[0].Spatial.Position = new Vector3(2, 0, 0);
    generated.Scene.Layers[0].Spatial.MaximumDistance = 100;
    generated.Scene.Layers[0].Spatial.ZoneId = "room-b";
    generated.Scene.Emitters.Clear();
    using StreamingSceneInstance instance = Compile(generated, new AudioFormat(16_000, 2, 128));
    instance.Start();
    instance.TrySetListener(new SoundListenerState(Vector3.Zero, Vector3.UnitZ, Vector3.UnitY, Vector3.Zero));
    instance.TrySetListenerZone("room-b");
    float sameZone = Peak(Render(instance, 4_000));
    instance.Reset(); instance.Start(); instance.TrySetListenerZone("room-a");
    float otherZone = Peak(Render(instance, 4_000));
    Assert(otherZone < sameZone * 0.35f, "Portal transmission did not attenuate a source in another zone.");
}



static void AcousticZoneEnvironmentSend()
{
    GeneratedSoundScene generated = Generate(new WindSceneGenerator(), 29);
    generated.Scene.Emitters.Clear();
    generated.Scene.AcousticZones.Add(new AcousticZoneDefinition { Id = "yard", EnvironmentBusId = "space", AmbientGain = 0.5f });
    generated.Scene.Layers[0].Spatial.ZoneId = "yard";
    using StreamingSceneInstance instance = Compile(generated, new AudioFormat(16_000, 2, 128));
    instance.Start();
    _ = Render(instance, 1_024);
    BusTelemetry environment = instance.Telemetry.Buses.Single(bus => bus.Id == "space");
    Assert(environment.Peak > 0.0001f, "A zoned voice did not feed its environment bus.");
}

static void VirtualCatchUpIsBounded()
{
    GeneratedSoundScene generated = Generate(new WindSceneGenerator(), 121);
    generated.Scene.Emitters.Clear();
    generated.Scene.Layers[0].Spatial.Enabled = true;
    generated.Scene.Layers[0].Spatial.Position = new Vector3(500, 0, 0);
    generated.Scene.Layers[0].Spatial.MaximumDistance = 20;
    foreach (SoundBusDefinition bus in generated.Scene.Buses) bus.Effects.Clear();
    using StreamingSceneInstance instance = Compile(
        generated,
        new AudioFormat(16_000, 2, 128),
        new SoundSceneCompileOptions { VirtualCatchUpBudgetFrames = 256 });
    instance.Start();
    _ = Render(instance, 16_000);
    Assert(instance.Telemetry.VirtualVoices == 1, "The inaudible loop layer was not virtualized.");
    instance.TrySetLayerSpatialState("wind", new SoundEmitterState(true, Vector3.Zero, Vector3.Zero, 1, 20, 0, 0));
    float[] first = Render(instance, 128);
    Assert(Peak(first) < 0.0001f, "A deeply virtualized graph ignored the bounded catch-up budget.");
    Assert(instance.Telemetry.VirtualVoices == 1, "The graph consumed an unbounded virtual backlog in one block.");
    _ = Render(instance, 20_000);
    Assert(instance.Telemetry.VirtualVoices == 0, "The graph never completed deterministic catch-up.");
}

static void SnapshotRestore()
{
    GeneratedSoundScene generated = Generate(new WindSceneGenerator(), 555);
    generated.Scene.Emitters.Clear();
    foreach (SoundBusDefinition bus in generated.Scene.Buses) bus.Effects.Clear();
    using StreamingSceneInstance instance = Compile(generated, new AudioFormat(16_000, 1, 128));
    instance.Start();
    _ = Render(instance, 8_000);
    SoundSceneSnapshot snapshot = instance.CaptureSnapshot();
    float[] firstFuture = Render(instance, 8_000);
    instance.RestoreSnapshot(snapshot);
    float[] secondFuture = Render(instance, 8_000);
    Assert(firstFuture.SequenceEqual(secondFuture), "Snapshot restore did not reproduce future graph samples.");
}

static void SnapshotMailbox()
{
    GeneratedSoundScene generated = Generate(new WindSceneGenerator(), 9901);
    generated.Scene.Emitters.Clear();
    foreach (SoundBusDefinition bus in generated.Scene.Buses) bus.Effects.Clear();
    using StreamingSceneInstance instance = Compile(generated, new AudioFormat(16_000, 1, 128));
    instance.Start();
    _ = Render(instance, 4_000);
    Assert(instance.TryRequestSnapshot(out long requestId), "The snapshot request could not be queued.");
    instance.Render(Span<float>.Empty, 0);
    Assert(instance.TryGetSnapshot(requestId, out SoundSceneSnapshot? snapshot) && snapshot is not null, "The requested snapshot was not published.");

    float[] firstFuture = Render(instance, 4_000);
    Assert(instance.TryRestoreSnapshot(snapshot!), "The prepared snapshot restore could not be queued.");
    instance.Render(Span<float>.Empty, 0);
    float[] secondFuture = Render(instance, 4_000);
    Assert(firstFuture.SequenceEqual(secondFuture), "Block-boundary snapshot restore did not reproduce future graph samples.");
}

static void MalformedSnapshotRejected()
{
    GeneratedSoundScene generated = Generate(new WindSceneGenerator(), 9902);
    generated.Scene.Emitters.Clear();
    foreach (SoundBusDefinition bus in generated.Scene.Buses) bus.Effects.Clear();
    using StreamingSceneInstance instance = Compile(generated, new AudioFormat(16_000, 1, 128));
    instance.Start();
    _ = Render(instance, 512);
    SoundSceneSnapshot snapshot = instance.CaptureSnapshot();
    Assert(snapshot.Voices.Count > 0, "The malformed-snapshot test did not capture an active voice.");
    snapshot.Voices[0].Gain = float.NaN;

    bool rejected = false;
    try
    {
        instance.TryRestoreSnapshot(snapshot);
    }
    catch (InvalidDataException)
    {
        rejected = true;
    }
    Assert(rejected, "A non-finite snapshot value reached the runtime command queue.");
}

static void PublishedTelemetry()
{
    GeneratedSoundScene generated = Generate(new EngineSceneGenerator(), 303);
    using StreamingSceneInstance instance = Compile(
        generated,
        new AudioFormat(16_000, 2, 128),
        new SoundSceneCompileOptions { TelemetryIntervalBlocks = 1, CommandQueueCapacity = 64 });
    instance.Start();
    instance.TryTrigger("engine.start");
    _ = Render(instance, 512);
    StreamingTelemetrySnapshot telemetry = instance.Telemetry;
    Assert(telemetry.CommandQueueCapacity == 64, "Telemetry did not report command queue capacity.");
    Assert(telemetry.MaximumVoices == generated.Scene.MaximumVoices, "Telemetry did not report the prepared voice limit.");
    Assert(telemetry.RenderDeadlineMilliseconds > 0, "Telemetry did not report an audio deadline.");
    Assert(telemetry.Buses.Count == generated.Scene.Buses.Count, "Telemetry bus publication was incomplete.");
    Assert(telemetry.Pools.Count == generated.Scene.Sounds.Count, "Telemetry pool publication was incomplete.");
    Assert(telemetry.StateMachines.Any(machine => machine.Id == "engine" && machine.CurrentState == "running"), "Telemetry did not publish state-machine state.");
}

static void HotReplacement()
{
    GeneratedSoundScene firstGenerated = Generate(new WindSceneGenerator(), 101);
    GeneratedSoundScene secondGenerated = Generate(new FireSceneGenerator(), 202);
    var format = new AudioFormat(16_000, 2, 128);
    var compiler = new SoundSceneCompiler();
    PreparedSoundScene first = compiler.Compile(firstGenerated.Scene, format, new InMemorySoundAssetResolver(firstGenerated.Assets));
    PreparedSoundScene second = compiler.Compile(secondGenerated.Scene, format, new InMemorySoundAssetResolver(secondGenerated.Assets));

    using var host = new StreamingSceneHost(first);
    host.Start();
    float[] before = new float[format.SamplesPerBlock];
    host.Render(before, format.BlockFrames);
    Assert(before.All(float.IsFinite), "The initial hosted scene produced invalid samples.");
    Assert(host.TryReplaceScene(second, crossfadeFrames: 512), "The replacement scene was not accepted.");
    float[] block = new float[format.SamplesPerBlock];
    for (int i = 0; i < 6; i++)
    {
        host.Render(block, format.BlockFrames);
        Assert(block.All(float.IsFinite), "The hot-replacement crossfade produced invalid samples.");
    }
    Assert(!host.IsReplacementPending, "The replacement did not complete after its crossfade.");
    Assert(host.DrainRetiredInstances() == 1, "The old scene was not returned for control-thread disposal.");
}

static void SceneMigration()
{
    SoundSceneDefinition scene = Generate(new WindSceneGenerator(), 818).Scene;
    var serializer = new SoundSceneSerializer(migrations: [new TestSceneMigrationV0ToV1()]);
    JsonObject document = JsonNode.Parse(serializer.Serialize(scene))!.AsObject();
    document["formatVersion"] = 0;
    document.Remove("displayName");
    SoundSceneDefinition migrated = serializer.Deserialize(document.ToJsonString());
    Assert(migrated.FormatVersion == SoundSceneDefinition.CurrentFormatVersion, "The scene migration did not advance to the current version.");
    Assert(migrated.DisplayName == "Migrated Scene", "The registered scene migration was not applied.");
}

static void SerializationRoundTrip()
{
    GeneratedSoundScene generated = Generate(new SpaceshipInteriorGenerator(), 91);
    var serializer = new SoundSceneSerializer();
    string json = serializer.Serialize(generated.Scene);
    SoundSceneDefinition restored = serializer.Deserialize(json);
    Assert(restored.Id == generated.Scene.Id, "Scene ID changed during serialization.");
    Assert(restored.Layers.Count == generated.Scene.Layers.Count, "Layer count changed during serialization.");
}

static void AllocationFreeRender()
{
    GeneratedSoundScene generated = Generate(new WindSceneGenerator(), 72);
    generated.Scene.Emitters.Clear();
    using StreamingSceneInstance instance = Compile(generated, new AudioFormat(16_000, 2, 128), new SoundSceneCompileOptions { TelemetryIntervalBlocks = 1000 });
    instance.Start();
    float[] buffer = new float[256];
    for (int i = 0; i < 20; i++) instance.Render(buffer, 128);
    long before = GC.GetAllocatedBytesForCurrentThread();
    for (int i = 0; i < 200; i++) instance.Render(buffer, 128);
    long after = GC.GetAllocatedBytesForCurrentThread();
    Assert(after == before, $"Prepared Render allocated {after - before} managed bytes.");
}

static void StressRender()
{
    GeneratedSoundScene generated = Generate(new IndustrialAmbienceGenerator(), 888);
    using StreamingSceneInstance instance = Compile(generated, new AudioFormat(8_000, 1, 256));
    instance.Start();
    float[] block = new float[256];
    for (int i = 0; i < 8_000 * 120 / 256; i++)
    {
        instance.Render(block, 256);
        Assert(block.All(float.IsFinite), "Stress render produced NaN or infinity.");
    }
    Assert(instance.CurrentSampleFrame > 8_000 * 100, "Stress render did not advance scene time.");
}


static void EditorPreviewCommands()
{
    GeneratedSoundScene generated = Generate(new WindSceneGenerator(), 5511);
    generated.Scene.Emitters.Clear();
    generated.Scene.EventClusters.Clear();
    generated.Scene.StateMachines.Clear();
    generated.Scene.Parameters.Clear();
    generated.Scene.ParameterBindings.Clear();
    foreach (SoundLayerDefinition existingLayer in generated.Scene.Layers)
    {
        existingLayer.StateMachineId = "";
        existingLayer.ActiveStates.Clear();
    }
    SoundLayerDefinition layer = generated.Scene.Layers[0];
    layer.FadeSeconds = 0.01;
    var machine = new SceneStateMachineDefinition
    {
        Id = "preview.machine",
        InitialState = "on",
        States = [new SceneStateDefinition { Id = "on" }, new SceneStateDefinition { Id = "off" }]
    };
    generated.Scene.StateMachines.Add(machine);

    using StreamingSceneInstance instance = Compile(generated, new AudioFormat(16_000, 2, 128));
    var controller = new StreamingSceneController(instance);
    controller.Start();
    float[] block = new float[256];
    for (int i = 0; i < 8; i++) instance.Render(block, 128);
    Assert(Peak(block) > 0.00001f, "The preview scene did not begin producing audio.");

    Assert(controller.TrySetLayerPreviewGain(layer.Id, 0f), "Layer preview gain command was rejected.");
    for (int i = 0; i < 12; i++) instance.Render(block, 128);
    Assert(Peak(block) < 0.0001f, "Layer preview mute did not fade the layer.");
    Assert(controller.TrySetLayerPreviewGain(layer.Id, 1f), "Layer preview unmute command was rejected.");
    for (int i = 0; i < 12; i++) instance.Render(block, 128);
    Assert(Peak(block) > 0.00001f, "Layer preview unmute did not restore the layer.");
    Assert(controller.TrySetState("preview.machine", "off"), "Direct preview state command was rejected.");
    for (int i = 0; i < 8; i++) instance.Render(block, 128);
    Assert(controller.Telemetry.StateMachines.Single(item => item.Id == "preview.machine").CurrentState == "off", "Direct state selection was not published through telemetry.");
}


static void StreamingBusTaps()
{
    GeneratedSoundScene generated = Generate(new WindSceneGenerator(), 7733);
    using StreamingSceneInstance instance = Compile(generated, new AudioFormat(8_000, 2, 128));
    var tap = new CountingBusTap();
    instance.SetBusTap(tap);
    instance.Start();
    float[] block = new float[256];
    for (int i = 0; i < 4; i++) instance.Render(block, 128);
    Assert(tap.BusIds.Contains("master"), "The master bus was not tapped.");
    Assert(tap.Frames >= 512, "The bus tap did not receive rendered frames.");
    instance.SetBusTap(null);
}

static float[] Render(StreamingSceneInstance instance, int frames)
{
    int channels = instance.Format.Channels;
    float[] result = new float[frames * channels];
    int written = 0;
    while (written < frames)
    {
        int count = Math.Min(instance.Format.BlockFrames, frames - written);
        instance.Render(result.AsSpan(written * channels, count * channels), count);
        written += count;
    }
    return result;
}

static float Peak(IEnumerable<float> samples) => samples.Max(sample => Math.Abs(sample));
static void Assert(bool condition, string message)
{
    if (!condition) throw new InvalidOperationException(message);
}


sealed class CountingBusTap : IStreamingBusTap
{
    public HashSet<string> BusIds { get; } = new(StringComparer.Ordinal);
    public long Frames { get; private set; }
    public bool TryWriteBus(string busId, ReadOnlySpan<float> interleavedSamples, int frameCount, AudioFormat format)
    {
        BusIds.Add(busId);
        Frames += frameCount;
        return true;
    }
}

sealed class TestSceneMigrationV0ToV1 : ISoundSceneMigration
{
    public int FromVersion => 0;
    public int ToVersion => 1;

    public JsonObject Migrate(JsonObject document)
    {
        JsonObject migrated = (JsonObject)document.DeepClone();
        migrated["formatVersion"] = 1;
        migrated["displayName"] = "Migrated Scene";
        return migrated;
    }
}
