using System.Text.Json.Nodes;
using Playroma.Sound.Authoring.Commands;
using Playroma.Sound.Authoring.Documents;
using Playroma.Sound.Authoring.Diagnostics;
using Playroma.Sound.Authoring.Export;
using Playroma.Sound.Authoring.Graphs;
using Playroma.Sound.Authoring.Projects;
using Playroma.Sound.Authoring.Services;
using Playroma.Sound.Authoring.Scenes;
using Playroma.Sound.Authoring.Workspace;
using Playroma.Sound.Core.Audio;
using Playroma.Sound.Graph.Definitions;
using Playroma.Sound.Graph.BuiltIns;

var tests = new (string Name, Action Run)[]
{
    ("Project serialization and path safety", ProjectSerialization),
    ("Project migration", ProjectMigration),
    ("Graph document dirty state and undo redo", GraphHistory),
    ("History merge keys", HistoryMerge),
    ("Generator request editable round trip", GeneratorRoundTrip),
    ("Autosave and recovery", AutosaveRecovery),
    ("Recovery document factory", RecoveryFactory),
    ("Clipboard package round trip", ClipboardRoundTrip),
    ("Platform-neutral command registry", CommandRegistry),
    ("Export profile and manifest planning", ExportPlanning),
    ("Selection service", SelectionService),
    ("Workspace creates and reopens assets", WorkspaceCreateOpen),
    ("Workspace project dirty tracking", WorkspaceDirtyTracking),
    ("Workspace validation includes closed documents", WorkspaceClosedValidation),
    ("Workspace asset rename updates scene references", WorkspaceRename),
    ("Workspace Save Project As relocates assets", WorkspaceRelocation),
    ("Project asset resolver uses unsaved playgen", ProjectResolver),
    ("Dependency tracker reports missing scene sounds", DependencyTracker),
    ("Recent project store ordering", RecentProjects),
    ("Background compilation completion", CompilationCoordinator),
    ("Structured streaming scene edits preserve references", StructuredSceneEditing),
    ("Visual graph operations preserve topology", VisualGraphOperations),
    ("Visual graph clipboard and layout", VisualGraphClipboardLayout),
    ("Export executor renders variations and analysis reports", ExportExecution)
};

int failures = 0;
foreach ((string name, Action run) in tests)
{
    try { run(); Console.WriteLine($"PASS: {name}"); }
    catch (Exception exception) { failures++; Console.Error.WriteLine($"FAIL: {name}\n{exception}"); }
}
Console.WriteLine($"{tests.Length - failures}/{tests.Length} authoring self-tests passed.");
return failures == 0 ? 0 : 1;

static void ProjectSerialization()
{
    var project = new AuthoringProjectDefinition { Id = "test", DisplayName = "Test" };
    project.Assets.Add(new ProjectAssetEntry { Id = "a", Kind = AuthoringAssetKind.SoundGraph, RelativePath = "Sounds/a.playsound" });
    var serializer = new AuthoringProjectSerializer();
    AuthoringProjectDefinition clone = serializer.Deserialize(serializer.Serialize(project));
    Assert(clone.Assets.Count == 1, "Asset was not serialized.");
    bool rejected = false;
    try { ProjectPath.NormalizeRelative("../escape.playsound"); } catch (InvalidOperationException) { rejected = true; }
    Assert(rejected, "Parent traversal was not rejected.");
    Assert(ProjectPath.NormalizeRelative("Sounds\\nested\\a.playsound") == "Sounds/nested/a.playsound", "Windows separators were not normalized portably.");
    rejected = false;
    try { ProjectPath.NormalizeRelative("C:\\outside\\a.playsound"); } catch (ArgumentException) { rejected = true; }
    Assert(rejected, "Windows drive path was not rejected on this platform.");
    rejected = false;
    try { ProjectPath.NormalizeRelative("Sounds/NUL.playsound"); } catch (InvalidOperationException) { rejected = true; }
    Assert(rejected, "Windows reserved device name was not rejected portably.");
}


static void ProjectMigration()
{
    var serializer = new AuthoringProjectSerializer(migrations: [new TestProjectMigration()]);
    AuthoringProjectDefinition project = serializer.Deserialize("""
        { "formatVersion": 0, "assets": [] }
        """);
    Assert(project.FormatVersion == 1 && project.Id == "migrated.project" && project.DisplayName == "Migrated Project", "Project migration was not applied.");
}

static void GraphHistory()
{
    string path = TempFile("history.playsound");
    var document = new SoundGraphDocument(path, new SoundGraphDefinition { Id = "history", DisplayName = "Before" });
    document.Mutate("Rename", graph => graph.DisplayName = "After");
    Assert(document.IsDirty && document.DisplayName == "After", "Mutation did not dirty the document.");
    Assert(document.Undo() && document.DisplayName == "Before" && !document.IsDirty, "Undo failed to restore the saved state.");
    Assert(document.Redo() && document.DisplayName == "After", "Redo failed.");
    document.Save();
    Assert(!document.IsDirty && File.Exists(path), "Save did not clear dirty state.");
}


static void HistoryMerge()
{
    var document = new SoundGraphDocument(TempFile("merge.playsound"), new SoundGraphDefinition { Id = "merge", DisplayName = "Original" });
    document.Mutate("Rename", graph => graph.DisplayName = "First", "displayName");
    document.Mutate("Rename", graph => graph.DisplayName = "Second", "displayName");
    Assert(document.Undo() && document.DisplayName == "Original", "Merged history did not undo to the original value.");
    Assert(!document.CanUndo, "Merged edits should occupy one undo entry.");
}

static void GeneratorRoundTrip()
{
    var serializer = new EditableGeneratorRequestSerializer();
    var request = new EditableGeneratorRequest { Id = "ui", DisplayName = "UI", GeneratorId = "interface", Description = new JsonObject { ["brightness"] = 0.5 } };
    EditableGeneratorRequest clone = serializer.Deserialize(serializer.Serialize(request));
    Assert(clone.Id == "ui" && clone.Description["brightness"]?.GetValue<double>() == 0.5, "Generator round trip failed.");
}

static void AutosaveRecovery()
{
    string root = TempDirectory();
    var service = new AuthoringAutosaveService(root);
    var document = new SoundGraphDocument(Path.Combine(root, "x.playsound"), new SoundGraphDefinition { Id = "x", DisplayName = "X" });
    document.Mutate("Change seed", graph => graph.RootSeed = 99);
    string path = service.Save("project", document);
    Assert(File.Exists(path), "Autosave file missing.");
    AutosaveEnvelope recovered = service.Scan("project").Single();
    Assert(recovered.Revision == document.Revision && recovered.Content.Contains("99", StringComparison.Ordinal), "Autosave recovery content is wrong.");
}


static void RecoveryFactory()
{
    string root = TempDirectory();
    var original = new SoundGraphDocument(Path.Combine(root, "recover.playsound"), new SoundGraphDefinition { Id = "recover", DisplayName = "Recovered" });
    original.Save();
    original.Mutate("Seed", graph => graph.RootSeed = 42);
    var service = new AuthoringAutosaveService(root);
    service.Save("project", original);
    AutosaveEnvelope envelope = service.Scan("project").Single();
    IAuthoringDocument recovered = RecoveryDocumentFactory.Create(envelope);
    Assert(recovered.DocumentId == "recover" && recovered.SerializeContent().Contains("42", StringComparison.Ordinal), "Recovery factory did not rebuild the document.");
    Assert(recovered.IsDirty, "Recovered content should remain dirty until the user explicitly saves it.");
}

static void ClipboardRoundTrip()
{
    var document = new SoundGraphDocument(TempFile("clip.playsound"), new SoundGraphDefinition { Id = "clip", DisplayName = "Clip" });
    var serializer = new AuthoringClipboardSerializer();
    AuthoringClipboardPackage package = serializer.Deserialize(serializer.Serialize(serializer.CopyDocument(document)));
    Assert(package.SourceDocumentId == "clip" && package.PayloadType == AuthoringDocumentKind.SoundGraph.ToString(), "Clipboard package failed.");
}


static void CommandRegistry()
{
    var document = new SoundGraphDocument(TempFile("command.playsound"), new SoundGraphDefinition { Id = "command", DisplayName = "Before" });
    document.Mutate("Rename", graph => graph.DisplayName = "After");
    AuthoringCommandRegistry commands = BuiltInAuthoringCommands.CreateDefault();
    var context = new AuthoringCommandContext(ActiveDocument: document);
    Assert(commands.GetState(BuiltInAuthoringCommands.SaveDocument, context).CanExecute, "Save command was not enabled for a dirty document.");
    commands.ExecuteAsync(BuiltInAuthoringCommands.SaveDocument, context).AsTask().GetAwaiter().GetResult();
    Assert(!document.IsDirty, "Save command did not save the document.");
    Assert(commands.GetState(BuiltInAuthoringCommands.Undo, context).CanExecute, "Undo command was not enabled.");
    commands.ExecuteAsync(BuiltInAuthoringCommands.Undo, context).AsTask().GetAwaiter().GetResult();
    Assert(document.DisplayName == "Before", "Undo command did not use the document history.");
}

static void ExportPlanning()
{
    string root = TempDirectory();
    string projectPath = Path.Combine(root, "export.playproject");
    using AuthoringWorkspace workspace = AuthoringWorkspace.Create(projectPath, "export", "Export");
    workspace.CreateGraph("sound", "Sound", "Sounds/sound.playsound");
    StreamingSceneDocument scene = workspace.CreateScene("scene", "Scene", "Scenes/scene.playstream");
    scene.Mutate("Reference sound", model => model.Sounds.Add(new Playroma.Sound.Streaming.Definitions.SoundReferenceDefinition { SoundId = "sound", PoolSize = 1 }));
    scene.Save();
    var profile = new AuthoringExportProfile
    {
        Id = "test.export",
        DisplayName = "Test Export",
        OutputDirectory = "Exports/Test",
        AssetIds = ["scene"]
    };
    var serializer = new AuthoringExportProfileSerializer();
    AuthoringExportProfile roundTrip = serializer.Deserialize(serializer.Serialize(profile));
    AuthoringExportPlan plan = new AuthoringExportPlanner().CreatePlan(workspace.Project, workspace.ProjectRoot, roundTrip, workspace.OpenDocuments);
    Assert(plan.CanExport && plan.Manifest.Items.Count == 1, "Export plan was not created.");
    Assert(plan.Manifest.Items[0].Dependencies.SequenceEqual(["sound"]), "Scene export dependency was not captured.");
}

static void SelectionService()
{
    var service = new AuthoringSelectionService();
    service.Set("doc", ["a", "b"], "b");
    Assert(service.GetPrimary("doc") == "b" && service.GetSelection("doc").Count == 2, "Selection was not retained.");
    service.Clear("doc");
    Assert(service.GetSelection("doc").Count == 0, "Selection was not cleared.");
}

static void WorkspaceCreateOpen()
{
    string root = TempDirectory();
    string projectPath = Path.Combine(root, "test.playproject");
    using (AuthoringWorkspace workspace = AuthoringWorkspace.Create(projectPath, "test", "Test"))
    {
        SoundGraphDocument graph = workspace.CreateGraph("graph", "Graph", "Sounds/graph.playsound");
        graph.Mutate("Set output", item => item.Output.NodeId = "none");
        workspace.SaveAll();
    }
    using AuthoringWorkspace reopened = AuthoringWorkspace.Open(projectPath);
    IAuthoringDocument document = reopened.OpenDocument("graph");
    Assert(document.DocumentId == "graph", "Workspace could not reopen asset.");
}


static void WorkspaceDirtyTracking()
{
    string root = TempDirectory();
    string projectPath = Path.Combine(root, "dirty.playproject");
    using AuthoringWorkspace workspace = AuthoringWorkspace.Create(projectPath, "dirty", "Dirty");
    Assert(!workspace.IsProjectDirty, "New workspace should start clean.");
    workspace.MutateProject(project => project.Metadata["changed"] = "true");
    Assert(workspace.IsProjectDirty, "Project mutation was not detected.");
    workspace.SaveProject();
    Assert(!workspace.IsProjectDirty, "Project save did not clear dirty state.");
}


static void WorkspaceClosedValidation()
{
    string root = TempDirectory();
    string projectPath = Path.Combine(root, "validate.playproject");
    using AuthoringWorkspace workspace = AuthoringWorkspace.Create(projectPath, "validate", "Validate");
    StreamingSceneDocument scene = workspace.CreateScene("closed.scene", "Closed Scene", "Scenes/closed.playstream");
    scene.Mutate("Missing emitter sound", model => model.Emitters.Add(new Playroma.Sound.Streaming.Definitions.SoundEventEmitterDefinition
    {
        Id = "missing-emitter",
        SoundIds = ["missing.sound"]
    }));
    scene.Save();
    Assert(workspace.CloseDocument("closed.scene"), "Scene did not close before workspace validation.");
    ValidationSummary summary = workspace.ValidateWorkspace();
    Assert(summary.Diagnostics.Any(item => item.Code == "DEPENDENCY001" && item.ObjectId == "missing.sound"), "Closed scene dependency was not validated.");
    Assert(workspace.OpenDocuments.Count == 0, "Workspace validation left a temporary document open.");
}

static void WorkspaceRename()
{
    string root = TempDirectory();
    string projectPath = Path.Combine(root, "rename.playproject");
    using AuthoringWorkspace workspace = AuthoringWorkspace.Create(projectPath, "rename", "Rename");
    workspace.CreateGraph("old.sound", "Old", "Sounds/old.playsound");
    StreamingSceneDocument scene = workspace.CreateScene("scene", "Scene", "Scenes/scene.playstream");
    scene.Mutate("Reference sound", model =>
    {
        model.Sounds.Add(new Playroma.Sound.Streaming.Definitions.SoundReferenceDefinition { SoundId = "old.sound", PoolSize = 1 });
        model.Layers.Add(new Playroma.Sound.Streaming.Definitions.SoundLayerDefinition { Id = "layer", SoundId = "old.sound" });
    });
    scene.Save();
    workspace.RenameAsset("old.sound", "new.sound");
    StreamingSceneDocument reopened = (StreamingSceneDocument)workspace.OpenDocument("scene");
    Assert(reopened.SerializeContent().Contains("new.sound", StringComparison.Ordinal) && !reopened.SerializeContent().Contains("old.sound", StringComparison.Ordinal), "Scene references were not updated during rename.");
}


static void WorkspaceRelocation()
{
    string sourceRoot = TempDirectory();
    string destinationRoot = TempDirectory();
    string sourceProject = Path.Combine(sourceRoot, "source.playproject");
    string destinationProject = Path.Combine(destinationRoot, "copy.playproject");
    using AuthoringWorkspace workspace = AuthoringWorkspace.Create(sourceProject, "relocate", "Relocate");
    SoundGraphDocument graph = workspace.CreateGraph("sound", "Sound", "Sounds/sound.playsound");
    graph.Mutate("Seed", model => model.RootSeed = 1234);
    workspace.SaveProjectAs(destinationProject);
    Assert(File.Exists(destinationProject), "Relocated project file is missing.");
    Assert(File.Exists(Path.Combine(destinationRoot, "Sounds", "sound.playsound")), "Relocated asset is missing.");
    Assert(graph.FilePath.StartsWith(destinationRoot, StringComparison.Ordinal), "Open document path was not moved with the project.");
}

static void ProjectResolver()
{
    string root = TempDirectory();
    string projectPath = Path.Combine(root, "test.playproject");
    using AuthoringWorkspace workspace = AuthoringWorkspace.Create(projectPath, "test", "Test");
    GeneratorRequestDocument request = workspace.CreateGeneratorRequest("gen", "Generator", "playroma.ui", "Generators/gen.playgen");
    request.Mutate("Description", item => item.Description = new JsonObject
    {
        ["kind"] = "confirm",
        ["importance"] = 0.5,
        ["friendliness"] = 0.8,
        ["urgency"] = 0.2,
        ["technology"] = 0.5,
        ["tonalBalance"] = 0.8,
        ["duration"] = 0.3,
        ["brightness"] = 0.6,
        ["noteCount"] = 2
    });
    request.Mutate("Seed", item => item.RootSeed = 99);
    SoundGraphDefinition resolved = workspace.SoundAssets.Resolve("gen");
    Assert(resolved.Id == "gen" && resolved.RootSeed == 99, "Workspace resolver did not use the unsaved .playgen document.");
}

static void DependencyTracker()
{
    var project = new AuthoringProjectDefinition { Id = "p" };
    var scene = new Playroma.Sound.Streaming.Definitions.SoundSceneDefinition { Id = "scene" };
    scene.Emitters.Add(new Playroma.Sound.Streaming.Definitions.SoundEventEmitterDefinition { Id = "emitter", SoundIds = ["missing"] });
    var document = new StreamingSceneDocument(TempFile("scene.playstream"), scene);
    IReadOnlyList<DocumentDependency> dependencies = new ProjectDependencyTracker().Analyze(project, TempDirectory(), document);
    Assert(dependencies.Count == 1 && !dependencies[0].Exists, "Missing dependency was not reported.");
}


static void RecentProjects()
{
    string root = TempDirectory();
    var store = new RecentProjectStore(Path.Combine(root, "recent.json"), capacity: 2);
    store.Touch(Path.Combine(root, "first.playproject"), "First");
    store.Touch(Path.Combine(root, "second.playproject"), "Second", pinned: true);
    store.Touch(Path.Combine(root, "third.playproject"), "Third");
    IReadOnlyList<RecentProjectEntry> entries = store.Load();
    Assert(entries.Count == 2 && entries[0].DisplayName == "Second" && entries[0].Pinned, "Pinned recent project was not retained and ordered first.");
}

static void CompilationCoordinator()
{
    var document = new SoundGraphDocument(TempFile("compile.playsound"), new SoundGraphDefinition { Id = "compile" });
    using var coordinator = new DocumentCompilationCoordinator();
    var resolver = new Playroma.Sound.Streaming.Assets.InMemorySoundAssetResolver(Array.Empty<SoundGraphDefinition>());
    var context = new AuthoringCompilationContext(new AudioFormat(48_000, 2, 128), resolver);
    using var completed = new ManualResetEventSlim(false);
    coordinator.CompilationCompleted += (_, _) => completed.Set();
    coordinator.Schedule(document, context, TimeSpan.Zero);
    Assert(completed.Wait(TimeSpan.FromSeconds(5)), "Compilation coordinator did not publish a result.");
}

static string TempDirectory()
{
    string path = Path.Combine(Path.GetTempPath(), "PlayromaSoundAuthoringTests", Guid.NewGuid().ToString("N"));
    Directory.CreateDirectory(path);
    return path;
}


static void StructuredSceneEditing()
{
    var scene = new Playroma.Sound.Streaming.Definitions.SoundSceneDefinition { Id = "edit.scene", DisplayName = "Edit Scene" };
    StreamingSceneObjectKey sound = StreamingSceneEditing.Add(scene, StreamingSceneObjectKind.Sound);
    StreamingSceneObjectKey bus = StreamingSceneEditing.Add(scene, StreamingSceneObjectKind.Bus);
    StreamingSceneObjectKey layer = StreamingSceneEditing.Add(scene, StreamingSceneObjectKind.Layer);
    var layerDefinition = (Playroma.Sound.Streaming.Definitions.SoundLayerDefinition)StreamingSceneEditing.Resolve(scene, layer)!;
    layerDefinition.SoundId = sound.Id;
    layerDefinition.BusId = bus.Id;

    var soundDefinition = (Playroma.Sound.Streaming.Definitions.SoundReferenceDefinition)StreamingSceneEditing.Resolve(scene, sound)!;
    soundDefinition.SoundId = "renamed.sound";
    sound = StreamingSceneEditing.PropagateRename(scene, sound, "renamed.sound");
    Assert(layerDefinition.SoundId == "renamed.sound", "Sound rename did not update layer references.");

    var busDefinition = (Playroma.Sound.Streaming.Definitions.SoundBusDefinition)StreamingSceneEditing.Resolve(scene, bus)!;
    busDefinition.Id = "renamed.bus";
    bus = StreamingSceneEditing.PropagateRename(scene, bus, "renamed.bus");
    Assert(layerDefinition.BusId == "renamed.bus", "Bus rename did not update layer routing.");

    StreamingSceneEditing.Add(scene, StreamingSceneObjectKind.BusSend, "master");
    Assert(scene.Buses.Single(item => item.Id == "master").Sends.Single().TargetBusId == "renamed.bus", "The nested send did not target the selected bus.");
    Assert(StreamingSceneEditing.Remove(scene, bus), "Bus removal failed.");
    Assert(layerDefinition.BusId == "master", "Removing a bus should reroute dependent layers to master.");
    Assert(scene.Buses.Single(item => item.Id == "master").Sends.Count == 0, "Removing a bus should remove sends that target it rather than creating a self-send.");

    StreamingSceneObjectKey duplicate = StreamingSceneEditing.Duplicate(scene, layer);
    Assert(scene.Layers.Count == 2 && duplicate.Id != layer.Id, "Layer duplication did not create a unique object.");
    Assert(StreamingSceneEditing.Move(scene, duplicate, -1), "Layer reorder failed.");
    StreamingSceneEditing.Add(scene, StreamingSceneObjectKind.Emitter);
    StreamingSceneEditing.Add(scene, StreamingSceneObjectKind.EventCluster);
    Assert(StreamingSceneEditing.Remove(scene, sound), "Sound removal failed.");
    Assert(scene.Layers.Count == 0, "Removing a sound should remove layers that can no longer resolve it.");
    Assert(scene.Emitters.Count == 0 && scene.EventClusters.Count == 0, "Removing the last sound from emitters and clusters should remove the now-invalid dependents.");
}


static void VisualGraphOperations()
{
    var registry = BuiltInGraphRegistry.CreateDefault();
    var graph = new SoundGraphDefinition { Id = "visual" };
    NodeDefinition tone = VisualGraphEditing.AddNode(graph, registry, "core.oscillator", new GraphNodePosition(20, 40), "tone");
    NodeDefinition gain = VisualGraphEditing.AddNode(graph, registry, "core.gain", new GraphNodePosition(280, 40), "gain");
    NodeDefinition output = VisualGraphEditing.AddNode(graph, registry, "core.output", new GraphNodePosition(540, 40), "output");
    VisualGraphEditing.Connect(graph, registry, tone.Id, "out", gain.Id, "in");
    VisualGraphEditing.Connect(graph, registry, gain.Id, "out", output.Id, "in");
    Assert(graph.Connections.Count == 2, "Visual graph connections were not added.");
    VisualGraphEditing.RenameNode(graph, "gain", "level");
    Assert(graph.Connections.Any(item => item.ToNodeId == "level") && graph.Connections.Any(item => item.FromNodeId == "level"), "Node rename did not update connections.");
    GraphConnectionValidation invalid = VisualGraphEditing.ValidateConnection(graph, registry, output.Id, "out", tone.Id, "out");
    Assert(!invalid.IsValid, "Connecting to an output port should be rejected.");
    VisualGraphEditing.RemoveNodes(graph, ["level"]);
    Assert(graph.Connections.Count == 0, "Removing a node should remove touching connections.");
}

static void VisualGraphClipboardLayout()
{
    var registry = BuiltInGraphRegistry.CreateDefault();
    var graph = new SoundGraphDefinition { Id = "clipboard" };
    NodeDefinition source = VisualGraphEditing.AddNode(graph, registry, "core.noise", new GraphNodePosition(0, 0), "noise");
    NodeDefinition output = VisualGraphEditing.AddNode(graph, registry, "core.output", new GraphNodePosition(500, 300), "output");
    VisualGraphEditing.Connect(graph, registry, source.Id, "out", output.Id, "in");
    graph.Editor.Groups.Add(new GraphGroupDefinition { Id = "signal", Title = "Signal", X = -20, Y = -20, Width = 740, Height = 420 });
    graph.Editor.Comments.Add(new GraphCommentDefinition { Id = "note", Text = "Copied note", X = 200, Y = 80 });
    GraphClipboardPackage package = VisualGraphEditing.Copy(graph, [source.Id, output.Id]);
    IReadOnlyList<NodeDefinition> pasted = VisualGraphEditing.Paste(graph, package, new GraphNodePosition(800, 80));
    Assert(pasted.Count == 2 && graph.Connections.Count == 2, "Pasting did not preserve the selected subgraph.");
    Assert(graph.Editor.Groups.Count == 2 && graph.Editor.Comments.Count == 2, "Pasting did not preserve copied groups and comments.");
    VisualGraphEditing.AutoLayout(graph, registry);
    Assert(graph.Nodes.All(node => node.Editor is not null), "Auto layout did not assign editor positions.");
    SoundGraphDefinition audition = VisualGraphEditing.CreateAuditionGraph(graph, registry, source.Id);
    Assert(audition.Nodes.Any(node => node.Id.StartsWith("audition-output", StringComparison.Ordinal)), "Audition graph did not add a temporary output node.");
}


static void ExportExecution()
{
    string root = TempDirectory();
    string projectPath = Path.Combine(root, "export.playproject");
    using AuthoringWorkspace workspace = AuthoringWorkspace.Create(projectPath, "export.project", "Export Project");
    SoundGraphDocument graph = workspace.CreateGraph("export.sound", "Export Sound", "Graphs/export.playsound");
    graph.Mutate("Create graph", model =>
    {
        model.Nodes.Add(new NodeDefinition { Id = "tone", TypeId = "core.oscillator" });
        model.Nodes.Add(new NodeDefinition { Id = "output", TypeId = "core.output" });
        model.Connections.Add(new ConnectionDefinition { FromNodeId = "tone", FromPortId = "out", ToNodeId = "output", ToPortId = "in" });
        model.Output.NodeId = "output";
    });
    graph.Save();
    workspace.SaveProject();
    graph.Mutate("Unsaved authoring change", model => model.DisplayName = "Unsaved Export Sound");
    var profile = new AuthoringExportProfile
    {
        Id = "test.export",
        OutputDirectory = "Exports/Test",
        AssetIds = ["export.sound"],
        SampleRate = 8_000,
        Channels = 1,
        BlockSize = 128,
        SceneDurationSeconds = 1,
        VariationCount = 2,
        WaveEncoding = AuthoringWaveEncoding.Float32
    };
    AuthoringExportPlan plan = workspace.CreateExportPlan(profile);
    Assert(plan.CanExport, "Export plan should be valid.");
    AuthoringExportExecutionResult result = new AuthoringExportExecutor().ExecuteAsync(workspace, plan).GetAwaiter().GetResult();
    Assert(result.Succeeded, result.Exception?.Message ?? "Export failed.");
    Assert(result.RenderedOutputs.Count == 2, "Variation outputs were not rendered.");
    Assert(result.RenderedOutputs.All(output => File.Exists(Path.Combine(result.OutputRoot, output.RelativePath.Replace('/', Path.DirectorySeparatorChar)))), "Rendered WAV is missing.");
    Assert(result.RenderedOutputs.All(output => File.Exists(Path.Combine(result.OutputRoot, output.RelativePath.Replace('/', Path.DirectorySeparatorChar)) + ".analysis.json")), "Analysis report is missing.");
    string sourceRelative = result.CopiedFiles.Single(path => path.EndsWith("export.playsound", StringComparison.Ordinal));
    string sourcePath = Path.Combine(result.OutputRoot, sourceRelative.Replace('/', Path.DirectorySeparatorChar));
    Assert(File.ReadAllText(sourcePath).Contains("Unsaved Export Sound", StringComparison.Ordinal), "Export did not preserve the current unsaved document snapshot.");
    Assert(File.Exists(result.ManifestPath), "Execution manifest is missing.");
}

static string TempFile(string name)
{
    string directory = TempDirectory();
    return Path.Combine(directory, name);
}

static void Assert(bool condition, string message)
{
    if (!condition) throw new InvalidOperationException(message);
}


file sealed class TestProjectMigration : IAuthoringProjectMigration
{
    public int FromVersion => 0;
    public int ToVersion => 1;

    public JsonObject Migrate(JsonObject document)
    {
        document["id"] = "migrated.project";
        document["displayName"] = "Migrated Project";
        return document;
    }
}
