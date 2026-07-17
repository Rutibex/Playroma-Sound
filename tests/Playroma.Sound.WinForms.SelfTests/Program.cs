using Playroma.Sound.Authoring.Documents;
using Playroma.Sound.Authoring.Workspace;
using Playroma.Sound.Core.Audio;
using Playroma.Sound.Graph.BuiltIns;
using Playroma.Sound.Graph.Compilation;
using Playroma.Sound.Graph.Examples;
using Playroma.Sound.Graph.Definitions;
using Playroma.Sound.Graph.Registry;
using Playroma.Sound.WinForms.Application;
using Playroma.Sound.WinForms.Controls;
using Playroma.Sound.WinForms.Dialogs;
using Playroma.Sound.WinForms.Models;
using Playroma.Sound.WinForms.Playback;

namespace Playroma.Sound.WinForms.SelfTests;

internal static class Program
{
    private static int _passed;

    [STAThread]
    private static int Main()
    {
        System.Windows.Forms.Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
        System.Windows.Forms.Application.EnableVisualStyles();
        Run("settings round trip", SettingsRoundTrip);
        Run("settings normalization", SettingsNormalization);
        Run("compiled graph streaming lifecycle", CompiledGraphStreamingLifecycle);
        Run("project inspector snapshot", ProjectInspectorSnapshot);
        Run("document inspector dirty state", DocumentInspectorDirtyState);
        Run("shell controls construct on STA", ShellControlsConstruct);
        Run("new asset dialog defaults", NewAssetDialogDefaults);
        Run("preview compilation exception diagnostics", PreviewExceptionDiagnostics);
        Run("streaming scene editor constructs", StreamingSceneEditorConstructs);
        Run("logical timeline accepts scene", TimelineAcceptsScene);
        Run("graph canvas constructs", GraphCanvasConstructs);
        Run("visual graph editor constructs", VisualGraphEditorConstructs);
        Run("descriptor parameter editor constructs", DescriptorParameterEditorConstructs);
        Run("analysis profiler control constructs", AnalysisProfilerConstructs);
        Run("export dialog constructs", ExportDialogConstructs);
        Console.WriteLine($"All {_passed} WinForms self-tests passed.");
        return 0;
    }

    private static void SettingsRoundTrip()
    {
        using TempDirectory temp = new();
        string path = Path.Combine(temp.Path, "settings.json");
        var store = new EditorSettingsStore(path);
        store.Save(new EditorSettings
        {
            LastProjectPath = "C:/Projects/example.playproject",
            LastAudioDeviceId = "device-7",
            MasterGain = 1.25f,
            WindowWidth = 1600,
            WindowHeight = 1000
        });
        EditorSettings loaded = store.Load();
        Equal("device-7", loaded.LastAudioDeviceId);
        Equal(1.25f, loaded.MasterGain);
        Equal(1600, loaded.WindowWidth);
    }

    private static void SettingsNormalization()
    {
        var settings = new EditorSettings
        {
            MasterGain = float.PositiveInfinity,
            AutosaveSeconds = 1,
            WindowWidth = 100,
            WindowHeight = 100,
            ExplorerWidth = 10
        };
        settings.Normalize();
        Equal(1f, settings.MasterGain);
        Equal(15, settings.AutosaveSeconds);
        Equal(900, settings.WindowWidth);
        Equal(600, settings.WindowHeight);
        Equal(180, settings.ExplorerWidth);
    }

    private static void CompiledGraphStreamingLifecycle()
    {
        var format = new AudioFormat(48_000, 2, 256);
        var compiler = new SoundGraphCompiler(BuiltInGraphRegistry.CreateDefault());
        var source = new CompiledGraphStreamingSource(compiler.Compile(GraphExamples.CreateLayeredImpact(), format));
        float[] block = new float[format.SamplesPerBlock];

        source.Start();
        Equal(format.BlockFrames, source.Render(block, format.BlockFrames));
        True(block.Any(sample => MathF.Abs(sample) > 0.000001f), "The started graph should produce audio.");

        source.Stop();
        Array.Fill(block, 1f);
        source.Render(block, format.BlockFrames);
        True(block.All(sample => sample == 0f), "A stopped source should emit silence.");

        source.Reset();
        Equal(0L, source.CurrentSampleFrame);
        True(!source.IsRunning, "Reset should leave the adapter stopped.");
    }

    private static void ProjectInspectorSnapshot()
    {
        using TempDirectory temp = new();
        string projectPath = Path.Combine(temp.Path, "test.playproject");
        using AuthoringWorkspace workspace = AuthoringWorkspace.Create(projectPath, "test.project", "Test Project");
        workspace.CreateGraph("test.graph", "Test Graph", "Sounds/test.playsound");
        var model = new ProjectInspectorModel(workspace);
        Equal("test.project", model.Id);
        Equal(1, model.AssetCount);
        Equal(1, model.OpenDocumentCount);
    }

    private static void DocumentInspectorDirtyState()
    {
        using TempDirectory temp = new();
        string path = Path.Combine(temp.Path, "document.playsound");
        var document = new SoundGraphDocument(path, GraphExamples.CreateLayeredImpact());
        document.Save();
        var clean = new DocumentInspectorModel(document);
        True(!clean.IsDirty, "Saved documents should be clean.");
        document.Mutate("Rename", model => model.DisplayName = "Changed");
        var dirty = new DocumentInspectorModel(document);
        True(dirty.IsDirty, "A committed edit should be dirty.");
        True(dirty.CanUndo, "The committed edit should be undoable.");
    }

    private static void ShellControlsConstruct()
    {
        using var explorer = new ProjectExplorerControl();
        using var diagnostics = new DiagnosticsControl();
        using var transport = new TransportControl();
        True(explorer.Controls.Count > 0, "Project explorer should contain controls.");
        True(diagnostics.Controls.Count > 0, "Diagnostics should contain controls.");
        True(transport.Controls.Count > 0, "Transport should contain controls.");
    }

    private static void NewAssetDialogDefaults()
    {
        using var dialog = new NewAssetDialog(AuthoringDocumentKind.StreamingScene);
        Equal(AuthoringDocumentKind.StreamingScene, dialog.DocumentKind);
        True(dialog.RelativePath.EndsWith(".playstream", StringComparison.Ordinal), "Scene assets should use .playstream.");
    }

    private static void PreviewExceptionDiagnostics()
    {
        var diagnostic = new Playroma.Sound.Authoring.Diagnostics.AuthoringDiagnostic(
            "TEST001",
            Playroma.Sound.Authoring.Diagnostics.AuthoringDiagnosticSeverity.Error,
            "Synthetic failure",
            "test");
        var result = new AuthoringCompilationResult(
            "test",
            1,
            AuthoringCompilationState.Failed,
            new Playroma.Sound.Authoring.Diagnostics.ValidationSummary([diagnostic]),
            null,
            TimeSpan.Zero);
        var exception = new PreviewCompilationException(result);
        True(exception.Message.Contains("TEST001", StringComparison.Ordinal), "Diagnostic codes should be included in preview errors.");
    }


    private static void StreamingSceneEditorConstructs()
    {
        using TempDirectory temp = new();
        var scene = new Playroma.Sound.Streaming.Definitions.SoundSceneDefinition { Id = "editor.scene", DisplayName = "Editor Scene" };
        scene.Buses.Add(new Playroma.Sound.Streaming.Definitions.SoundBusDefinition { Id = "preview", ParentId = "master" });
        scene.Parameters.Add(new Playroma.Sound.Streaming.Definitions.SceneParameterDefinition { Id = "intensity", DisplayName = "Intensity", Minimum = 0, Maximum = 1, DefaultValue = 0.5f });
        var document = new StreamingSceneDocument(Path.Combine(temp.Path, "editor.playstream"), scene);
        using var preview = new DocumentPreviewSession();
        using var editor = new StreamingSceneEditorControl(document, preview);
        True(editor.Controls.Count > 0, "The streaming scene editor should construct a structured surface.");
        True(!editor.HasUnappliedChanges, "A newly constructed structured editor should have no pending JSON.");
    }

    private static void TimelineAcceptsScene()
    {
        var scene = new Playroma.Sound.Streaming.Definitions.SoundSceneDefinition { Id = "timeline", DisplayName = "Timeline" };
        scene.Layers.Add(new Playroma.Sound.Streaming.Definitions.SoundLayerDefinition { Id = "bed", SoundId = "sound" });
        scene.Emitters.Add(new Playroma.Sound.Streaming.Definitions.SoundEventEmitterDefinition { Id = "events", SoundIds = ["sound"] });
        using var timeline = new SceneTimelineControl { Size = new Size(800, 400) };
        timeline.SetScene(scene, new Playroma.Sound.Authoring.Scenes.StreamingSceneObjectKey(Playroma.Sound.Authoring.Scenes.StreamingSceneObjectKind.Layer, "bed"));
        timeline.SetPlaybackFrame(48_000);
        True(timeline.AutoScrollMinSize.Height > 0, "The timeline did not create logical rows.");
    }


    private static void GraphCanvasConstructs()
    {
        using var canvas = new GraphCanvasControl(BuiltInGraphRegistry.CreateDefault()) { Size = new Size(900, 600) };
        canvas.SetGraph(GraphExamples.CreateLayeredImpact(), false);
        canvas.FitAll();
        True(canvas.Graph.Nodes.Count > 0, "The graph canvas should accept a graph definition.");
        True(canvas.Zoom > 0, "The graph canvas should maintain a legal zoom.");
    }

    private static void VisualGraphEditorConstructs()
    {
        using TempDirectory temp = new();
        string projectPath = Path.Combine(temp.Path, "visual.playproject");
        using AuthoringWorkspace workspace = AuthoringWorkspace.Create(projectPath, "visual", "Visual");
        SoundGraphDocument document = workspace.CreateGraph("sound", "Sound", "Sounds/sound.playsound");
        document.ReplaceModel(GraphExamples.CreateLayeredImpact(), "Use example graph");
        using var preview = new DocumentPreviewSession();
        using var editor = new SoundGraphEditorControl(document, workspace, preview);
        True(editor.Controls.Count > 0, "The visual graph editor should construct its complete surface.");
        True(!editor.HasUnappliedChanges, "A newly constructed visual editor should not have pending raw JSON.");
    }

    private static void DescriptorParameterEditorConstructs()
    {
        var registry = BuiltInGraphRegistry.CreateDefault();
        NodeTypeDescriptor descriptor = registry.GetRequiredFactory("core.oscillator").Descriptor;
        var node = new NodeDefinition { Id = "tone", TypeId = descriptor.TypeId };
        foreach (GraphParameterDescriptor parameter in descriptor.Parameters) node.Parameters[parameter.Id] = parameter.DefaultValue;
        using var editor = new DescriptorParameterEditorControl();
        editor.SetNode(node, descriptor);
        True(editor.Controls.Count > 0, "Descriptor parameter editor should create controls from node metadata.");
    }


    private static void AnalysisProfilerConstructs()
    {
        using var preview = new DocumentPreviewSession();
        using var control = new AnalysisProfilerControl { Size = new Size(900, 400) };
        preview.CaptureProfilerSample();
        control.UpdateFrom(preview);
        True(control.Controls.Count > 0, "Analysis profiler control did not construct.");
    }

    private static void ExportDialogConstructs()
    {
        using TempDirectory temp = new();
        string projectPath = Path.Combine(temp.Path, "export.playproject");
        using AuthoringWorkspace workspace = AuthoringWorkspace.Create(projectPath, "export", "Export");
        SoundGraphDocument document = workspace.CreateGraph("sound", "Sound", "Graphs/sound.playsound");
        document.ReplaceModel(GraphExamples.CreateLayeredImpact(), "Example");
        document.Save();
        workspace.SaveProject();
        using var dialog = new ExportProjectDialog(workspace);
        True(dialog.Controls.Count > 0, "Export dialog did not construct.");
    }

    private static void Run(string name, Action test)
    {
        try
        {
            test();
            _passed++;
            Console.WriteLine($"PASS: {name}");
        }
        catch (Exception exception)
        {
            Console.Error.WriteLine($"FAIL: {name}\n{exception}");
            Environment.Exit(1);
        }
    }

    private static void True(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }

    private static void Equal<T>(T expected, T actual) where T : notnull
    {
        if (!EqualityComparer<T>.Default.Equals(expected, actual))
            throw new InvalidOperationException($"Expected '{expected}', received '{actual}'.");
    }

    private sealed class TempDirectory : IDisposable
    {
        public TempDirectory()
        {
            Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "PlayromaSoundWinForms-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Path);
        }
        public string Path { get; }
        public void Dispose()
        {
            try { Directory.Delete(Path, true); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }
}
