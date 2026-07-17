using Playroma.Sound.Core.Audio;
using Playroma.Sound.Core.IO;
using Playroma.Sound.Core.Rendering;
using Playroma.Sound.Generators.Contracts;
using Playroma.Sound.Generators.Descriptions;
using Playroma.Sound.Generators.Generators;
using Playroma.Sound.Generators.Presets;
using Playroma.Sound.Generators.Profiles;
using Playroma.Sound.Graph.BuiltIns;
using Playroma.Sound.Graph.Compilation;
using Playroma.Sound.Graph.Definitions;
using Playroma.Sound.Graph.Serialization;

string outputDirectory = args.Length > 0 ? args[0] : Path.Combine(Environment.CurrentDirectory, "Generated", "Generators");
Directory.CreateDirectory(outputDirectory);
var format = new AudioFormat(48_000, 2, 512);
var compiler = new SoundGraphCompiler(BuiltInGraphRegistry.CreateDefault());
var serializer = new SoundGraphSerializer();
var context = new SoundGenerationContext
{
    RootSeed = 92_811,
    FamilySeed = 44_001,
    QualityMode = SoundQualityMode.RealtimeHigh
};

foreach (IGeneratorPreset preset in BuiltInPresetCatalog.All)
{
    SoundGraphDefinition definition = preset.Generate(context with { RootSeed = context.RootSeed + (ulong)preset.Id.Length });
    string safeName = preset.Id.Replace('.', '-');
    serializer.Save(Path.Combine(outputDirectory, $"{safeName}.playsound"), definition);
    RenderedSound rendered = OfflineRenderer.RenderUntilComplete(compiler.Compile(definition, format), format, 20);
    WavWriter.Write(Path.Combine(outputDirectory, $"{safeName}.wav"), rendered, WavEncoding.Pcm16);
    Console.WriteLine($"Rendered {preset.Id,-35} {rendered.Duration.TotalSeconds,6:0.00}s  {definition.Nodes.Count,2} nodes");
}

var footsteps = new FootstepGenerator().GenerateSet(
    new FootstepDescription
    {
        Footwear = FootwearType.Boot,
        Surface = SoundMaterial.Concrete,
        Environment = AcousticEnvironment.UrbanStreet,
        Wetness = .35f,
        Weight = .62f,
        Gait = FootstepGait.Run
    },
    context with { GraphId = "footstep.boot-concrete.family", DisplayName = "Boot Concrete" },
    count: 8);

string familyDirectory = Path.Combine(outputDirectory, "FootstepFamily");
Directory.CreateDirectory(familyDirectory);
for (int i = 0; i < footsteps.Variations.Count; i++)
{
    SoundGraphDefinition definition = footsteps.Variations[i];
    serializer.Save(Path.Combine(familyDirectory, $"footstep-{i + 1:00}.playsound"), definition);
    RenderedSound rendered = OfflineRenderer.RenderUntilComplete(compiler.Compile(definition, format), format, 8);
    WavWriter.Write(Path.Combine(familyDirectory, $"footstep-{i + 1:00}.wav"), rendered);
}

Console.WriteLine($"Generated files in: {Path.GetFullPath(outputDirectory)}");
