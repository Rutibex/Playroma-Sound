using System.Runtime.InteropServices;
using Playroma.Sound.Core.Audio;
using Playroma.Sound.Core.IO;
using Playroma.Sound.NAudio.Buffering;
using Playroma.Sound.NAudio.Playback;
using Playroma.Sound.NAudio.Recording;
using Playroma.Sound.Streaming.Runtime;

var tests = new (string Name, Action Run)[]
{
    ("Ring buffer preserves wrapped frame order", RingBufferWraps),
    ("Ring buffer rejects overwrite and under-read", RingBufferBounds),
    ("Provider preserves matching float format", ProviderDirect),
    ("Provider maps mono to stereo", ProviderMonoToStereo),
    ("Provider linearly changes sample rate", ProviderResamples),
    ("Provider emits silence and counts underruns", ProviderUnderruns),
    ("Provider replaces non-finite samples", ProviderSanitizes),
    ("Provider publishes master peak and RMS", ProviderMeters),
    ("Master recorder writes a finalized WAV", MasterRecorderWritesWave),
    ("Queued source stop drains at a safe boundary", SourceStopDrains),
    ("Player construction is device-independent", PlayerConstruction)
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
        Console.Error.WriteLine($"FAIL  {name}: {exception}");
    }
}
if (failures > 0) Environment.Exit(1);
Console.WriteLine($"All {tests.Length} NAudio host self-tests passed.");

static void RingBufferWraps()
{
    var ring = new PlaybackRingBuffer(2, 4);
    float[] first = [1, 10, 2, 20, 3, 30];
    Assert(ring.Write(first, 3) == 3, "Initial write failed.");
    float[] read = new float[4];
    Assert(ring.Read(read, 2) == 2, "Initial read failed.");
    Assert(read.SequenceEqual(new float[] { 1, 10, 2, 20 }), "Initial frame order changed.");
    float[] second = [4, 40, 5, 50, 6, 60];
    Assert(ring.Write(second, 3) == 3, "Wrapped write failed.");
    float[] final = new float[8];
    Assert(ring.Read(final, 4) == 4, "Wrapped read failed.");
    Assert(final.SequenceEqual(new float[] { 3, 30, 4, 40, 5, 50, 6, 60 }), "Wrapped frame order changed.");
}

static void RingBufferBounds()
{
    var ring = new PlaybackRingBuffer(1, 4);
    Assert(ring.Write(new float[] { 1, 2, 3, 4, 5 }, 5) == 4, "The ring overwrote unread frames.");
    float[] destination = new float[8];
    Assert(ring.Read(destination, 8) == 4, "The ring read beyond available frames.");
    Assert(ring.AvailableReadFrames == 0 && ring.AvailableWriteFrames == 4, "Ring counters did not recover.");
}

static void ProviderDirect()
{
    var format = new AudioFormat(48_000, 2, 8);
    var ring = new PlaybackRingBuffer(2, 16);
    var telemetry = new PlaybackTelemetry();
    telemetry.ConfigureSource(48_000, 2, ring.CapacityFrames, () => ring.AvailableReadFrames, () => ring.FillRatio);
    var provider = new PlayromaSampleProvider(ring, format, 48_000, 2, telemetry);
    float[] source = [0.1f, -0.1f, 0.2f, -0.2f, 0.3f, -0.3f];
    ring.Write(source, 3);
    float[] result = ReadFloats(provider, 3);
    Assert(result.SequenceEqual(source), "Matching-format samples changed.");
}

static void ProviderMonoToStereo()
{
    var format = new AudioFormat(48_000, 1, 8);
    var ring = new PlaybackRingBuffer(1, 16);
    var telemetry = NewTelemetry(ring, format);
    var provider = new PlayromaSampleProvider(ring, format, 48_000, 2, telemetry);
    ring.Write(new float[] { 0.25f, -0.5f }, 2);
    float[] result = ReadFloats(provider, 2);
    Assert(result.SequenceEqual(new float[] { 0.25f, 0.25f, -0.5f, -0.5f }), "Mono samples were not duplicated.");
}

static void ProviderResamples()
{
    var format = new AudioFormat(48_000, 1, 8);
    var ring = new PlaybackRingBuffer(1, 32);
    var telemetry = NewTelemetry(ring, format);
    var provider = new PlayromaSampleProvider(ring, format, 24_000, 1, telemetry);
    ring.Write(new float[] { 0f, 0.1f, 0.2f, 0.3f, 0.4f, 0.5f, 0.6f, 0.7f }, 8);
    float[] result = ReadFloats(provider, 3);
    Assert(Math.Abs(result[0] - 0f) < 0.00001f, "First downsampled frame is wrong.");
    Assert(Math.Abs(result[1] - 0.2f) < 0.00001f, "Second downsampled frame is wrong.");
    Assert(Math.Abs(result[2] - 0.4f) < 0.00001f, "Third downsampled frame is wrong.");
}

static void ProviderUnderruns()
{
    var format = new AudioFormat(48_000, 2, 8);
    var ring = new PlaybackRingBuffer(2, 16);
    var telemetry = NewTelemetry(ring, format);
    var provider = new PlayromaSampleProvider(ring, format, 48_000, 2, telemetry);
    float[] result = ReadFloats(provider, 4);
    Assert(result.All(sample => sample == 0f), "Underrun did not emit silence.");
    PlaybackTelemetrySnapshot snapshot = telemetry.Capture();
    Assert(snapshot.UnderrunCallbacks == 1 && snapshot.UnderrunFrames == 4, "Underrun telemetry is wrong.");
}

static void ProviderSanitizes()
{
    var format = new AudioFormat(48_000, 1, 8);
    var ring = new PlaybackRingBuffer(1, 16);
    var telemetry = NewTelemetry(ring, format);
    var provider = new PlayromaSampleProvider(ring, format, 48_000, 1, telemetry);
    ring.Write(new float[] { float.NaN, float.PositiveInfinity, 0.5f }, 3);
    float[] result = ReadFloats(provider, 3);
    Assert(result.SequenceEqual(new float[] { 0f, 0f, 0.5f }), "Non-finite samples escaped the provider.");
    Assert(telemetry.Capture().NonFiniteSamplesReplaced == 2, "Sanitization telemetry is wrong.");
}


static void ProviderMeters()
{
    var format = new AudioFormat(48_000, 1, 8);
    var ring = new PlaybackRingBuffer(1, 16);
    var telemetry = NewTelemetry(ring, format);
    var provider = new PlayromaSampleProvider(ring, format, 48_000, 1, telemetry);
    ring.Write(new float[] { 0.5f, -0.25f }, 2);
    _ = ReadFloats(provider, 2);
    PlaybackTelemetrySnapshot snapshot = telemetry.Capture();
    float expectedRms = MathF.Sqrt(((0.5f * 0.5f) + (0.25f * 0.25f)) / 2f);
    Assert(Math.Abs(snapshot.MasterPeak - 0.5f) < 0.00001f, "Master peak telemetry is wrong.");
    Assert(Math.Abs(snapshot.MasterRms - expectedRms) < 0.00001f, "Master RMS telemetry is wrong.");
    Assert(Math.Abs(snapshot.MaximumMasterPeak - 0.5f) < 0.00001f, "Maximum master peak telemetry is wrong.");
}

static void MasterRecorderWritesWave()
{
    string path = Path.Combine(Path.GetTempPath(), $"playroma-naudio-{Guid.NewGuid():N}.wav");
    try
    {
        var format = new AudioFormat(16_000, 1, 64);
        var ring = new PlaybackRingBuffer(1, 256);
        var telemetry = NewTelemetry(ring, format);
        var provider = new PlayromaSampleProvider(ring, format, 16_000, 1, telemetry);
        using var recorder = new MasterRecorder(format, 500, telemetry);
        provider.SetRecorder(recorder);
        recorder.Start(path, WavEncoding.Pcm16);
        float[] source = Enumerable.Range(0, 128).Select(index => MathF.Sin(index * 0.1f) * 0.5f).ToArray();
        ring.Write(source, 128);
        _ = ReadFloats(provider, 128);
        recorder.Stop();

        byte[] bytes = File.ReadAllBytes(path);
        Assert(bytes.Length == 44 + (128 * 2), "Recorded WAV length is wrong.");
        Assert(System.Text.Encoding.ASCII.GetString(bytes, 0, 4) == "RIFF", "RIFF header is missing.");
        Assert(System.Text.Encoding.ASCII.GetString(bytes, 8, 4) == "WAVE", "WAVE header is missing.");
        Assert(telemetry.Capture().RecordedFrames == 128, "Recorded frame telemetry is wrong.");
    }
    finally
    {
        if (File.Exists(path)) File.Delete(path);
    }
}


static void SourceStopDrains()
{
    using var source = new DeferredStopSource(new AudioFormat(48_000, 2, 64), tailBlocks: 3);
    source.Start();
    float[] scratch = new float[source.Format.SamplesPerBlock];
    StreamingSourceLifecycle.StopAtBoundary(source, scratch, 1_000);
    Assert(!source.IsRunning, "The deferred source remained running after boundary drain.");
    Assert(source.RenderCalls == 3, "The configured source tail was not drained exactly.");
}

static void PlayerConstruction()
{
    using var source = new ConstantSource(new AudioFormat(48_000, 2, 128));
    using var player = new WasapiStreamingPlayer(source, new WasapiPlaybackOptions { BufferMilliseconds = 200, PrebufferMilliseconds = 50 });
    PlaybackTelemetrySnapshot snapshot = player.TelemetrySnapshot;
    Assert(snapshot.SourceSampleRate == 48_000 && snapshot.SourceChannels == 2, "Source telemetry was not configured.");
    Assert(snapshot.State == WasapiPlaybackHostState.Stopped, "A newly constructed player is not stopped.");
}

static PlaybackTelemetry NewTelemetry(PlaybackRingBuffer ring, AudioFormat format)
{
    var telemetry = new PlaybackTelemetry();
    telemetry.ConfigureSource(format.SampleRate, format.Channels, ring.CapacityFrames, () => ring.AvailableReadFrames, () => ring.FillRatio);
    return telemetry;
}

static float[] ReadFloats(PlayromaSampleProvider provider, int frames)
{
    byte[] bytes = new byte[frames * provider.WaveFormat.BlockAlign];
    int read = provider.Read(bytes, 0, bytes.Length);
    Assert(read == bytes.Length, "Provider returned a partial byte count.");
    return MemoryMarshal.Cast<byte, float>(bytes).ToArray();
}

static void Assert(bool condition, string message)
{
    if (!condition) throw new InvalidOperationException(message);
}

sealed class ConstantSource : IStreamingAudioSource, IDisposable
{
    public ConstantSource(AudioFormat format) => Format = format;
    public AudioFormat Format { get; }
    public long CurrentSampleFrame { get; private set; }
    public bool IsRunning { get; private set; }
    public void Start() => IsRunning = true;
    public void Stop() => IsRunning = false;
    public void Reset() => CurrentSampleFrame = 0;
    public int Render(Span<float> destination, int requestedFrames)
    {
        int samples = requestedFrames * Format.Channels;
        destination[..samples].Fill(0.125f);
        CurrentSampleFrame += requestedFrames;
        return requestedFrames;
    }
    public void Dispose() { }
}

sealed class DeferredStopSource : IStreamingAudioSource, IDisposable
{
    private readonly int _tailBlocks;
    private int _remainingTailBlocks;
    private bool _stopPending;

    public DeferredStopSource(AudioFormat format, int tailBlocks)
    {
        Format = format;
        _tailBlocks = tailBlocks;
    }

    public AudioFormat Format { get; }
    public long CurrentSampleFrame { get; private set; }
    public bool IsRunning { get; private set; }
    public int RenderCalls { get; private set; }

    public void Start()
    {
        IsRunning = true;
        _stopPending = false;
        _remainingTailBlocks = _tailBlocks;
    }

    public void Stop() => _stopPending = true;

    public void Reset()
    {
        IsRunning = false;
        _stopPending = false;
        _remainingTailBlocks = 0;
        CurrentSampleFrame = 0;
    }

    public int Render(Span<float> destination, int requestedFrames)
    {
        if (requestedFrames == 0) return 0;
        destination[..(requestedFrames * Format.Channels)].Clear();
        RenderCalls++;
        CurrentSampleFrame += requestedFrames;
        if (_stopPending && --_remainingTailBlocks <= 0) IsRunning = false;
        return requestedFrames;
    }

    public void Dispose() { }
}
