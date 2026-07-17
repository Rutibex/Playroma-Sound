using Playroma.Sound.Authoring.Diagnostics;
using Playroma.Sound.Authoring.Documents;
using Playroma.Sound.Authoring.Export;
using Playroma.Sound.Authoring.Services;
using Playroma.Sound.Authoring.Workspace;
using Playroma.Sound.Core.Audio;

string projectPath = args.Length > 0 ? Path.GetFullPath(args[0]) : FindExampleProject();
Console.WriteLine($"Opening: {projectPath}");

using AuthoringWorkspace workspace = AuthoringWorkspace.Open(projectPath);
Console.WriteLine($"Project: {workspace.Project.DisplayName} ({workspace.Project.Assets.Count} assets)");
foreach (var asset in workspace.Project.Assets)
    Console.WriteLine($"  {asset.Kind,-16} {asset.Id,-36} {asset.RelativePath}");

IAuthoringDocument scene = workspace.OpenDocument("scene.authoring-preview");
ValidationSummary validation = workspace.ValidateWorkspace();
Console.WriteLine($"Validation: {validation.ErrorCount} errors, {validation.WarningCount} warnings");
foreach (AuthoringDiagnostic diagnostic in validation.Diagnostics.Take(10))
    Console.WriteLine($"  {diagnostic.Severity,-11} {diagnostic.Code}: {diagnostic.Message}");

var format = new AudioFormat(48_000, 2, 256);
AuthoringCompilationResult result = await scene.CompileAsync(workspace.CreateCompilationContext(format));
Console.WriteLine($"Compilation: {result.State} in {result.Duration.TotalMilliseconds:F1} ms");

if (workspace.Project.ExportProfiles.Count > 0)
{
    AuthoringExportProfile profile = workspace.LoadExportProfile(workspace.Project.ExportProfiles[0]);
    AuthoringExportPlan plan = workspace.CreateExportPlan(profile);
    Console.WriteLine($"Export plan: {plan.Manifest.Items.Count} items, {plan.Validation.ErrorCount} errors, output {plan.OutputRoot}");
}

if (scene is StreamingSceneDocument sceneDocument)
{
    sceneDocument.Mutate("Change preview seed", model => model.RootSeed++);
    Console.WriteLine($"Dirty after edit: {sceneDocument.IsDirty}; undo: {sceneDocument.UndoDescription}");
    sceneDocument.Undo();
    Console.WriteLine($"Dirty after undo: {sceneDocument.IsDirty}");
}

string autosaveRoot = Path.Combine(Path.GetTempPath(), "PlayromaSound", "AutosaveDemo");
var autosave = new AuthoringAutosaveService(autosaveRoot);
Console.WriteLine($"Recovery entries currently available: {autosave.Scan(workspace.Project.Id).Count}");

return validation.HasErrors || !result.Succeeded ? 1 : 0;

static string FindExampleProject()
{
    foreach (string start in new[] { Environment.CurrentDirectory, AppContext.BaseDirectory })
    {
        DirectoryInfo? directory = new(Path.GetFullPath(start));
        while (directory is not null)
        {
            string candidate = Path.Combine(directory.FullName, "content", "PlayromaSoundExamples.playproject");
            if (File.Exists(candidate)) return candidate;
            directory = directory.Parent;
        }
    }
    throw new FileNotFoundException("Could not locate content/PlayromaSoundExamples.playproject. Pass a .playproject path as the first argument.");
}
