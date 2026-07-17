using Playroma.Sound.Core.Audio;
using Playroma.Sound.Core.IO;
using Playroma.Sound.NAudio.Devices;
using Playroma.Sound.NAudio.Playback;
using Playroma.Sound.Streaming.Assets;
using Playroma.Sound.Streaming.Compilation;
using Playroma.Sound.Streaming.Generators;
using Playroma.Sound.Streaming.Runtime;

if (!OperatingSystem.IsWindows())
{
    Console.Error.WriteLine("The NAudio/WASAPI demo requires Windows.");
    return;
}

var catalog = new AudioDeviceCatalog();
IReadOnlyList<AudioDeviceInfo> devices = catalog.GetRenderDevices();
Console.WriteLine("Available WASAPI render devices:");
foreach (AudioDeviceInfo device in devices)
{
    string marker = device.IsDefaultMultimedia ? " [default]" : string.Empty;
    Console.WriteLine($"  {device.FriendlyName}{marker}\n    {device.Id}\n    mix={device.MixSampleRate} Hz, {device.MixChannels} ch, {device.MixBitsPerSample}-bit {device.MixEncoding}");
}

string? requestedDeviceId = GetOption("--device");
string? recordingPath = GetOption("--record");
int seconds = int.TryParse(GetOption("--seconds"), out int parsedSeconds) ? Math.Clamp(parsedSeconds, 1, 3_600) : 20;
AudioDeviceSelection selection = string.IsNullOrWhiteSpace(requestedDeviceId)
    ? AudioDeviceSelection.Default()
    : AudioDeviceSelection.Specific(requestedDeviceId);

GeneratedSoundScene generated = new EngineSceneGenerator().Generate(
    new StreamingSceneDescription { Intensity = 0.65f, Activity = 0.55f },
    new StreamingSceneGenerationContext { RootSeed = 6_002, SceneId = "demo.engine", DisplayName = "Engine Demo" });
var format = new AudioFormat(48_000, 2, 512);
PreparedSoundScene prepared = new SoundSceneCompiler().Compile(
    generated.Scene,
    format,
    new InMemorySoundAssetResolver(generated.Assets));
using var sceneHost = new StreamingSceneHost(prepared);
using var player = new WasapiStreamingPlayer(
    sceneHost,
    new WasapiPlaybackOptions
    {
        Device = selection,
        LatencyMilliseconds = 80,
        BufferMilliseconds = 400,
        PrebufferMilliseconds = 100,
        AutoRecoverDevice = true
    });

player.Faulted += (_, eventArgs) => Console.Error.WriteLine($"Playback fault: {eventArgs.Exception.Message} (recover={eventArgs.RecoveryWillBeAttempted})");
player.DeviceRecovered += (_, eventArgs) => Console.WriteLine($"Recovered on: {eventArgs.DeviceName}");
player.Start();
sceneHost.TryTrigger("engine.start");
sceneHost.TrySetParameter("intensity", 0.72f);
if (!string.IsNullOrWhiteSpace(recordingPath)) player.StartRecording(recordingPath, WavEncoding.Pcm16);

Console.WriteLine($"Playing for {seconds} seconds. Press Ctrl+C to stop early.");
bool cancelled = false;
Console.CancelKeyPress += (_, eventArgs) =>
{
    eventArgs.Cancel = true;
    cancelled = true;
};

for (int elapsed = 0; elapsed < seconds && !cancelled; elapsed++)
{
    if (elapsed == seconds / 3) sceneHost.TrySetParameter("intensity", 0.95f);
    if (elapsed == (seconds * 2) / 3) sceneHost.TryTrigger("engine.damage");
    Thread.Sleep(1_000);
    PlaybackTelemetrySnapshot telemetry = player.TelemetrySnapshot;
    Console.WriteLine($"{elapsed + 1,3}s  fill={telemetry.RingFillRatio,6:P0}  underrun={telemetry.UnderrunFrames,8}  renderPeak={telemetry.PeakProducerRenderMilliseconds,7:F3} ms");
}

player.StopRecording();
player.Stop();
PlaybackTelemetrySnapshot final = player.TelemetrySnapshot;
Console.WriteLine($"Stopped. outputFrames={final.OutputFramesDelivered}, underrunFrames={final.UnderrunFrames}, recoveries={final.DeviceRecoveries}");

string? GetOption(string name)
{
    for (int i = 0; i < args.Length - 1; i++)
        if (StringComparer.OrdinalIgnoreCase.Equals(args[i], name)) return args[i + 1];
    return null;
}
