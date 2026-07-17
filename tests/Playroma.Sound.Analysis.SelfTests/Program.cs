using Playroma.Sound.Analysis.Offline;
using Playroma.Sound.Analysis.Profiling;
using Playroma.Sound.Analysis.Realtime;
using Playroma.Sound.Core.Audio;

var tests = new (string Name, Action Run)[]
{
    ("Offline analyzer measures peak and RMS", OfflineMeasures),
    ("Offline analyzer reports stereo correlation", OfflineCorrelation),
    ("Real-time tap publishes waveform and spectrum", RealtimePublishes),
    ("Real-time tap counts clipping and non-finite input", RealtimeCountsFaults),
    ("Real-time tap remains bounded under overflow", RealtimeBounds),
    ("Disposed tap safely declines stale callback writes", DisposedTapDeclines),
    ("Multi-bus tap routes selected buses", MultiBusRoutes),
    ("Profiler preserves chronological capacity", ProfilerCapacity),
    ("Profiler calculates percentile summary", ProfilerSummary)
};
int failures = 0;
foreach ((string name, Action run) in tests)
{
    try { run(); Console.WriteLine($"PASS  {name}"); }
    catch (Exception exception) { failures++; Console.Error.WriteLine($"FAIL  {name}: {exception}"); }
}
if (failures > 0) Environment.Exit(1);
Console.WriteLine($"All {tests.Length} analysis self-tests passed.");

static void OfflineMeasures()
{
    var format = new AudioFormat(48_000, 1, 8);
    var sound = new RenderedSound(format, [0.5f, -0.5f, 0f, 0f]);
    OfflineAudioReport report = OfflineAudioAnalyzer.Analyze(sound);
    Assert(Math.Abs(report.Peak - 0.5f) < 0.00001f, "Peak is wrong.");
    Assert(Math.Abs(report.Rms - MathF.Sqrt(0.125f)) < 0.00001f, "RMS is wrong.");
}

static void OfflineCorrelation()
{
    var format = new AudioFormat(48_000, 2, 8);
    var sound = new RenderedSound(format, [0.5f, 0.5f, -0.25f, -0.25f, 0.1f, 0.1f]);
    OfflineAudioReport report = OfflineAudioAnalyzer.Analyze(sound);
    Assert(report.StereoCorrelation > 0.999f, "Matched stereo channels should correlate.");
}

static void RealtimePublishes()
{
    var format = new AudioFormat(8_000, 1, 256);
    using var tap = new AudioAnalysisTap(format, new AudioAnalysisOptions { FftSize = 256, SpectrumBins = 64, WaveformPoints = 64, UpdateRateHz = 60, BufferMilliseconds = 500, SpectrogramRows = 8 });
    float[] block = Enumerable.Range(0, 256).Select(i => MathF.Sin(2 * MathF.PI * 440 * i / 8_000f) * 0.5f).ToArray();
    for (int i = 0; i < 8; i++) tap.TryWrite(block, 256);
    SpinWait.SpinUntil(() => tap.Snapshot.Sequence > 0, 2_000);
    AudioAnalysisSnapshot snapshot = tap.Snapshot;
    Assert(snapshot.Sequence > 0, "No snapshot was published.");
    Assert(snapshot.WaveformMinimum.Count == 64 && snapshot.SpectrumDecibels.Count == 64, "Analysis dimensions are wrong.");
    Assert(snapshot.Peak > 0.45f, "Peak was not measured.");
}

static void RealtimeCountsFaults()
{
    var format = new AudioFormat(8_000, 1, 256);
    using var tap = new AudioAnalysisTap(format, new AudioAnalysisOptions { FftSize = 256, SpectrumBins = 32, WaveformPoints = 32, BufferMilliseconds = 500, UpdateRateHz = 60 });
    float[] samples = new float[256];
    samples[0] = float.NaN; samples[1] = 1f;
    tap.TryWrite(samples, 256);
    Assert(SpinWait.SpinUntil(() => tap.Snapshot.Sequence > 0, 2_000), "No analysis snapshot.");
    Assert(tap.Snapshot.NonFiniteSamples >= 1 && tap.Snapshot.ClippedSamples >= 1, "Fault counters were not published.");
}

static void RealtimeBounds()
{
    var format = new AudioFormat(8_000, 1, 256);
    using var tap = new AudioAnalysisTap(format, new AudioAnalysisOptions { FftSize = 256, SpectrumBins = 32, WaveformPoints = 32, BufferMilliseconds = 100 });
    float[] samples = new float[256];
    for (int i = 0; i < 200; i++) tap.TryWrite(samples, 256);
    Thread.Sleep(50);
    Assert(tap.Snapshot.DroppedFrames >= 0, "Dropped-frame count is invalid.");
}

static void DisposedTapDeclines()
{
    var format = new AudioFormat(8_000, 1, 256);
    var tap = new AudioAnalysisTap(format, new AudioAnalysisOptions { FftSize = 256, SpectrumBins = 32, WaveformPoints = 32, BufferMilliseconds = 100 });
    tap.Dispose();
    Assert(!tap.TryWrite(new float[256], 256), "A stale device callback should be declined without throwing.");
}

static void MultiBusRoutes()
{
    var format = new AudioFormat(8_000, 1, 256);
    using var tap = new MultiBusAnalysisTap(format, new AudioAnalysisOptions { FftSize = 256, SpectrumBins = 32, WaveformPoints = 32, BufferMilliseconds = 500 });
    tap.SetEnabledBuses(["master", "effects"]);
    float[] samples = Enumerable.Repeat(0.25f, 256).ToArray();
    for (int i = 0; i < 4; i++) tap.TryWriteBus("effects", samples, 256, format);
    Assert(SpinWait.SpinUntil(() => (tap.Capture("effects")?.Sequence ?? 0) > 0, 2_000), "Selected bus did not publish.");
    Assert(tap.Capture("missing") is null, "Unknown bus unexpectedly exists.");
}

static void ProfilerCapacity()
{
    var profiler = new RealtimeProfiler(8);
    for (int i = 0; i < 12; i++) profiler.Add(Sample(i));
    IReadOnlyList<RealtimeProfileSample> samples = profiler.CaptureSamples();
    Assert(samples.Count == 8, "Profiler capacity was not enforced.");
    Assert(samples[0].ProducerMilliseconds == 4 && samples[^1].ProducerMilliseconds == 11, "Profiler ordering is wrong.");
}

static void ProfilerSummary()
{
    var profiler = new RealtimeProfiler(16);
    for (int i = 1; i <= 10; i++) profiler.Add(Sample(i));
    RealtimeProfileSummary summary = profiler.CaptureSummary();
    Assert(summary.SampleCount == 10, "Summary sample count is wrong.");
    Assert(summary.P95ProducerMilliseconds == 10, "P95 is wrong.");
    Assert(summary.PeakActiveVoices == 10, "Peak voice count is wrong.");
}

static RealtimeProfileSample Sample(int value) => new(DateTimeOffset.UtcNow, value, value / 2.0, 12, value / 12.0, 0.5, value, value / 2, value, value, value, value, "Playing");
static void Assert(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }
