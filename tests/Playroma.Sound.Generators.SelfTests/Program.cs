using Playroma.Sound.Core.Audio;
using Playroma.Sound.Core.Rendering;
using Playroma.Sound.Generators.Contracts;
using Playroma.Sound.Generators.Descriptions;
using Playroma.Sound.Generators.Generators;
using Playroma.Sound.Generators.Mutation;
using Playroma.Sound.Generators.Presets;
using Playroma.Sound.Generators.Profiles;
using Playroma.Sound.Graph.BuiltIns;
using Playroma.Sound.Graph.Compilation;
using Playroma.Sound.Graph.Definitions;
using Playroma.Sound.Graph.Registry;
using Playroma.Sound.Graph.Serialization;
using Playroma.Sound.Graph.Validation;

var tests = new (string Name, Action Run)[]
{
    ("All built-in generators validate", AllGeneratorsValidate),
    ("Noise burst macros target source nodes", NoiseBurstMacrosTargetSources),
    ("Generation is deterministic", GenerationIsDeterministic),
    ("Variation family is deterministic and distinct", VariationFamily),
    ("Preset graphs compile mono and stereo", PresetsCompile),
    ("Generated effects render finite samples", GeneratedEffectsRender),
    ("Draft quality respects budgets", DraftBudget),
    ("Mutation preserves validation", MutationPreservesValidation),
    ("Material and environment profiles are complete", ProfilesAreComplete),
    ("Generator catalog dispatches descriptions", CatalogDispatch),
    ("Generator request round trip", GeneratorRequestRoundTrip),
    ("Expressive generators expose phrases", ExpressiveGeneratorsExposePhrases),
    ("Classic handheld cries use hardware channels", ClassicHandheldCriesUseHardwareChannels),
    ("Phase eight synthesis engines are registered", PhaseEightEnginesAreRegistered),
    ("Tone sequences render every hybrid synthesis mode", ToneSequencesRenderEveryHybridMode),
    ("Phase eight universal families expose metadata", PhaseEightFamiliesExposeMetadata),
    ("Long expressive effects render", LongExpressiveEffectsRender),
    ("Randomized generation fuzz", FuzzGeneration)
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
    Console.Error.WriteLine($"{failures} generator self-test(s) failed.");
    Environment.Exit(1);
}

Console.WriteLine($"All {tests.Length} generator self-tests passed.");

static GraphNodeRegistry Registry() => BuiltInGraphRegistry.CreateDefault();
static SoundGenerationContext Context(SoundQualityMode quality = SoundQualityMode.RealtimeHigh) => new()
{
    RootSeed = 9_281,
    FamilySeed = 4_401,
    QualityMode = quality
};

static IReadOnlyList<SoundGraphDefinition> GenerateAll(SoundGenerationContext context) =>
[
    new InterfaceSoundGenerator().Generate(new InterfaceSoundDescription(), context),
    new ImpactGenerator().Generate(new ImpactDescription(), context),
    new ExplosionGenerator().Generate(new ExplosionDescription(), context),
    new WeaponGenerator().Generate(new WeaponDescription(), context),
    new FootstepGenerator().Generate(new FootstepDescription(), context),
    new MagicGenerator().Generate(new MagicDescription(), context),
    new RetroGameGenerator().Generate(new RetroSoundDescription(), context),
    new CreatureVoiceGenerator().Generate(new CreatureVoiceDescription(), context),
    new CreatureCryGenerator().Generate(new CreatureCryDescription(), context),
    new ClassicHandheldCryGenerator().Generate(new ClassicHandheldCryDescription(), context),
    new MelodicEffectGenerator().Generate(new MelodicEffectDescription(), context),
    new ComplexMagicGenerator().Generate(new ComplexMagicDescription(), context),
    new CreatureActionGenerator().Generate(new CreatureActionDescription(), context),
    new CombatSequenceGenerator().Generate(new CombatSequenceDescription(), context),
    new DestructionGenerator().Generate(new DestructionDescription(), context),
    new MaterialFoleyGenerator().Generate(new MaterialFoleyDescription(), context),
    new MovementGenerator().Generate(new MovementDescription(), context),
    new LiquidGenerator().Generate(new LiquidDescription(), context),
    new ElementalEnergyGenerator().Generate(new ElementalEnergyDescription(), context),
    new EnvironmentSoundGenerator().Generate(new EnvironmentDescription(), context),
    new MachineGenerator().Generate(new MachineDescription(), context),
    new VehicleGenerator().Generate(new VehicleDescription(), context),
    new ScienceFictionGenerator().Generate(new ScienceFictionDescription(), context),
    new HorrorGenerator().Generate(new HorrorDescription(), context),
    new CartoonGenerator().Generate(new CartoonDescription(), context),
    new HouseholdGenerator().Generate(new HouseholdDescription(), context),
    new SignalGenerator().Generate(new SignalDescription(), context),
    new CrowdSportsGenerator().Generate(new CrowdSportsDescription(), context),
    new TransformationGenerator().Generate(new TransformationDescription(), context),
    new AbstractSynthGenerator().Generate(new AbstractSynthDescription(), context),
    new ProceduralSequenceGenerator().Generate(new ProceduralSequenceDescription(), context)
];

static void AllGeneratorsValidate()
{
    var validator = new GraphValidator(Registry());
    foreach (SoundGraphDefinition graph in GenerateAll(Context()))
    {
        GraphValidationReport report = validator.Validate(graph);
        Assert(!report.HasErrors, $"{graph.Id} failed validation: {string.Join("; ", report.Diagnostics.Select(item => item.Message))}");
        Assert(graph.Metadata.ContainsKey("generator.id"), $"{graph.Id} lacks generator provenance.");
        Assert(graph.Macros.Count > 0, $"{graph.Id} exposes no runtime macros.");
    }
}

static void NoiseBurstMacrosTargetSources()
{
    SoundGenerationContext context = Context();
    SoundGraphDefinition[] graphs =
    [
        new CreatureVoiceGenerator().Generate(new CreatureVoiceDescription(), context),
        new FootstepGenerator().Generate(new FootstepDescription(), context),
        new MagicGenerator().Generate(new MagicDescription(), context)
    ];

    foreach (SoundGraphDefinition graph in graphs)
    {
        foreach (MacroBinding binding in graph.Macros.SelectMany(macro => macro.Bindings))
        {
            Assert(GraphValidator.TryParseTargetPath(binding.TargetPath, out string nodeId, out string parameterId),
                $"Invalid macro target syntax: {binding.TargetPath}.");
            NodeDefinition node = graph.Nodes.Single(item => item.Id == nodeId);
            if (parameterId == "amplitude")
            {
                Assert(node.TypeId is "core.noise" or "core.oscillator" or "core.gesture-oscillator",
                    $"Amplitude macro targets non-source node '{nodeId}' ({node.TypeId}).");
            }
        }
    }
}

static void GenerationIsDeterministic()
{
    var generator = new ImpactGenerator();
    var serializer = new SoundGraphSerializer();
    var description = new ImpactDescription { MaterialA = SoundMaterial.Glass, MaterialB = SoundMaterial.Steel, Breakage = .72f };
    string first = serializer.Serialize(generator.Generate(description, Context()));
    string second = serializer.Serialize(generator.Generate(description, Context()));
    Assert(first == second, "Equal descriptions and seeds did not serialize identically.");
}

static void VariationFamily()
{
    var generator = new FootstepGenerator();
    var description = new FootstepDescription { Surface = SoundMaterial.Stone, LooseDebris = .7f };
    SoundVariationSet first = generator.GenerateSet(description, Context(), 6);
    SoundVariationSet second = generator.GenerateSet(description, Context(), 6);
    var serializer = new SoundGraphSerializer();
    for (int i = 0; i < first.Variations.Count; i++)
    {
        Assert(serializer.Serialize(first.Variations[i]) == serializer.Serialize(second.Variations[i]), "Variation family regeneration was not exact.");
        Assert(first.Variations[i].Metadata["description.surface"] == second.Variations[i].Metadata["description.surface"], "Family identity changed.");
    }
    Assert(serializer.Serialize(first.Variations[0]) != serializer.Serialize(first.Variations[1]), "Variation indices did not create distinct definitions.");
}

static void PresetsCompile()
{
    var compiler = new SoundGraphCompiler(Registry());
    foreach (IGeneratorPreset preset in BuiltInPresetCatalog.All)
    {
        SoundGraphDefinition graph = preset.Generate(Context());
        _ = compiler.Compile(graph, new AudioFormat(44_100, 1, 256));
        _ = compiler.Compile(graph, new AudioFormat(48_000, 2, 512));
    }
}

static void GeneratedEffectsRender()
{
    var compiler = new SoundGraphCompiler(Registry());
    var format = new AudioFormat(48_000, 2, 512);
    foreach (SoundGraphDefinition graph in GenerateAll(Context(SoundQualityMode.RealtimeLow)))
    {
        RenderedSound sound = OfflineRenderer.RenderUntilComplete(compiler.Compile(graph, format), format, 20);
        Assert(sound.FrameCount > 0, $"{graph.Id} rendered no frames.");
        Assert(sound.Samples.All(float.IsFinite), $"{graph.Id} rendered NaN or infinity.");
        float peak = sound.Samples.Max(sample => Math.Abs(sample));
        Assert(peak <= 1.05f, $"{graph.Id} exceeded its protected peak ceiling: {peak}.");
    }
}

static void DraftBudget()
{
    SoundComplexityBudget budget = SoundComplexityBudget.ForQuality(SoundQualityMode.Draft);
    foreach (SoundGraphDefinition graph in GenerateAll(Context(SoundQualityMode.Draft)))
    {
        int processors = graph.Nodes.Count(node => node.TypeId.StartsWith("dsp.", StringComparison.Ordinal));
        Assert(graph.Nodes.Count <= budget.MaximumNodes, $"{graph.Id} exceeded draft node budget.");
        Assert(processors <= budget.MaximumProcessors, $"{graph.Id} exceeded draft processor budget.");
    }
}

static void MutationPreservesValidation()
{
    SoundGraphDefinition graph = new ExplosionGenerator().Generate(new ExplosionDescription(), Context());
    SoundGraphDefinition mutated = new SoundMutator(Registry()).Mutate(graph, new MutationOptions
    {
        Seed = 123,
        Amount = .2f,
        LockedPaths = new HashSet<string>(["node:sub-shock/parameter:frequencyHz"], StringComparer.Ordinal)
    });
    GraphValidationReport report = new GraphValidator(Registry()).Validate(mutated);
    Assert(!report.HasErrors, "Mutated graph failed validation.");
    Assert(mutated.Macros.Count == graph.Macros.Count, "Mutation changed macro layout.");
}

static void ProfilesAreComplete()
{
    Assert(MaterialProfiles.All.Count == Enum.GetValues<SoundMaterial>().Length, "Material profile library is incomplete.");
    Assert(EnvironmentProfiles.All.Count == Enum.GetValues<AcousticEnvironment>().Length, "Environment profile library is incomplete.");
}

static void CatalogDispatch()
{
    SoundGeneratorCatalog catalog = SoundGeneratorCatalog.CreateDefault();
    SoundGraphDefinition graph = catalog.Generate(InterfaceSoundGenerator.Id, new InterfaceSoundDescription { Kind = InterfaceSoundKind.Success }, Context());
    Assert(graph.Metadata["generator.id"] == InterfaceSoundGenerator.Id, "Catalog dispatched to the wrong generator.");
}

static void GeneratorRequestRoundTrip()
{
    var serializer = new SoundGeneratorRequestSerializer();
    var generator = new ImpactGenerator();
    var context = Context() with { GraphId = "request.impact", DisplayName = "Request Impact" };
    string json = serializer.Serialize(context.GraphId!, context.DisplayName!, generator,
        new ImpactDescription { MaterialA = SoundMaterial.Brass, MaterialB = SoundMaterial.Wood }, context);
    SoundGraphDefinition graph = serializer.Generate(json, SoundGeneratorCatalog.CreateDefault());
    Assert(graph.Id == "request.impact", "Generator request did not preserve graph ID.");
    Assert(graph.Metadata["description.materialA"] == SoundMaterial.Brass.ToString(), "Generator request did not preserve its typed description.");
}

static void ExpressiveGeneratorsExposePhrases()
{
    SoundGenerationContext context = Context(SoundQualityMode.RealtimeHigh);
    SoundGraphDefinition cry = new CreatureCryGenerator().Generate(new CreatureCryDescription { Syllables = 5 }, context);
    SoundGraphDefinition melodic = new MelodicEffectGenerator().Generate(new MelodicEffectDescription { Notes = 8, Harmony = .5f }, context);
    SoundGraphDefinition magic = new ComplexMagicGenerator().Generate(new ComplexMagicDescription { MotifNotes = 9 }, context);
    Assert(cry.Nodes.Count(node => node.TypeId == "core.gesture-oscillator") >= 3, "Creature cry did not create gesture syllables.");
    Assert(melodic.Nodes.Count(node => node.TypeId == "core.gesture-oscillator") >= 4, "Melodic effect did not create a phrase.");
    Assert(magic.Metadata["description.stages"].Contains("afterglow", StringComparison.Ordinal), "Complex magic stage metadata is incomplete.");
}

static void ClassicHandheldCriesUseHardwareChannels()
{
    SoundGraphDefinition graph = new ClassicHandheldCryGenerator().Generate(
        new ClassicHandheldCryDescription { Archetype = ClassicHandheldCryArchetype.Rattle, Syllables = 8, Complexity = .8f, Noise = .8f },
        Context(SoundQualityMode.RealtimeHigh));
    NodeDefinition sequence = graph.Nodes.Single(node => node.TypeId == "core.handheld-cry-sequence");
    string pulse1Program = sequence.Parameters["pulse1Program"].AsString();
    string pulse2Program = sequence.Parameters["pulse2Program"].AsString();
    string noiseProgram = sequence.Parameters["noiseProgram"].AsString();
    Assert(pulse1Program.Count(character => character == '|') >= 7, "Handheld cry pulse 1 is not a multi-command phrase.");
    Assert(pulse2Program.Count(character => character == '|') >= 7, "Handheld cry pulse 2 is not a multi-command counter-voice.");
    Assert(noiseProgram.Count(character => character == '|') >= 7, "Handheld cry noise is not independently sequenced.");
    Assert(graph.Nodes.All(node => node.TypeId != "dsp.bitcrusher"), "Handheld cry substituted bit crushing for hardware-style synthesis.");
    Assert(graph.Metadata["description.hardwareModel"].Contains("LFSR", StringComparison.Ordinal), "Handheld cry lacks hardware provenance metadata.");
}


static void PhaseEightEnginesAreRegistered()
{
    GraphNodeRegistry registry = Registry();
    Assert(registry.GetRequiredFactory("core.hybrid-synth").Descriptor.TypeId == "core.hybrid-synth", "Hybrid synth node was not registered.");
    Assert(registry.GetRequiredFactory("core.tone-sequence").Descriptor.TypeId == "core.tone-sequence", "Tone sequence node was not registered.");
    Assert(registry.GetRequiredFactory("core.procedural-texture").Descriptor.TypeId == "core.procedural-texture", "Procedural texture node was not registered.");
}

static void ToneSequencesRenderEveryHybridMode()
{
    var compiler = new SoundGraphCompiler(Registry());
    var format = new AudioFormat(44_100, 1, 256);
    foreach (Playroma.Sound.Core.Generation.HybridSynthesisMode mode in Enum.GetValues<Playroma.Sound.Core.Generation.HybridSynthesisMode>())
    {
        SoundGraphDefinition graph = new AbstractSynthGenerator().Generate(new AbstractSynthDescription
        {
            Kind = AbstractSynthKind.Blip,
            SynthesisMode = mode,
            Structure = UniversalPhraseStructure.Triple,
            Duration = .08f,
            Complexity = .55f
        }, Context(SoundQualityMode.RealtimeLow));
        Assert(graph.Nodes.Any(node => node.TypeId == "core.tone-sequence" && node.Parameters["synthesisMode"].AsString() == mode.ToString()),
            $"Tone sequence did not retain synthesis mode {mode}.");
        RenderedSound sound = OfflineRenderer.RenderUntilComplete(compiler.Compile(graph, format), format, 3);
        Assert(sound.FrameCount > 0 && sound.Samples.All(float.IsFinite), $"Tone sequence mode {mode} did not render finite audio.");
    }
}

static void PhaseEightFamiliesExposeMetadata()
{
    SoundGraphDefinition[] graphs =
    [
        new CreatureActionGenerator().Generate(new CreatureActionDescription { Action = CreatureActionKind.Evolve }, Context()),
        new CombatSequenceGenerator().Generate(new CombatSequenceDescription { Action = CombatSequenceKind.Railgun }, Context()),
        new EnvironmentSoundGenerator().Generate(new EnvironmentDescription { Kind = EnvironmentKind.AlienPlanet }, Context()),
        new AbstractSynthGenerator().Generate(new AbstractSynthDescription
        {
            Kind = AbstractSynthKind.GranularCloud,
            PitchContour = UniversalPitchContour.Rising,
            RhythmStyle = UniversalRhythmStyle.Swing,
            EnvelopeStyle = UniversalEnvelopeStyle.Plucked,
            Emotion = UniversalEmotion.Triumphant,
            EnergyState = UniversalEnergyState.Overcharged,
            Condition = UniversalCondition.Polished,
            StereoStyle = UniversalStereoStyle.Wide,
            Structure = UniversalPhraseStructure.Triple
        }, Context()),
        new ProceduralSequenceGenerator().Generate(new ProceduralSequenceDescription { Kind = ProceduralSequenceKind.PortalOpenClose }, Context())
    ];
    foreach (SoundGraphDefinition graph in graphs)
    {
        Assert(graph.Metadata.ContainsKey("description.synthesisMode"), $"{graph.Id} lacks synthesis metadata.");
        Assert(graph.Metadata.ContainsKey("description.variationMode"), $"{graph.Id} lacks variation metadata.");
        Assert(graph.Metadata.ContainsKey("description.pitchContour"), $"{graph.Id} lacks pitch-contour metadata.");
        Assert(graph.Metadata.ContainsKey("description.rhythmStyle"), $"{graph.Id} lacks rhythm metadata.");
        Assert(graph.Metadata.ContainsKey("description.envelopeStyle"), $"{graph.Id} lacks envelope metadata.");
        Assert(graph.Metadata.ContainsKey("description.emotion"), $"{graph.Id} lacks emotion metadata.");
        Assert(graph.Metadata.ContainsKey("description.energyState"), $"{graph.Id} lacks energy-state metadata.");
        Assert(graph.Metadata.ContainsKey("description.condition"), $"{graph.Id} lacks condition metadata.");
        Assert(graph.Metadata.ContainsKey("description.stereoStyle"), $"{graph.Id} lacks stereo-style metadata.");
        Assert(graph.Nodes.Any(node => node.TypeId is "core.hybrid-synth" or "core.tone-sequence" or "core.procedural-texture"),
            $"{graph.Id} did not use a phase-eight synthesis source.");
    }
}

static void LongExpressiveEffectsRender()
{
    var compiler = new SoundGraphCompiler(Registry());
    var format = new AudioFormat(48_000, 2, 512);
    SoundGraphDefinition[] graphs =
    [
        new CreatureCryGenerator().Generate(new CreatureCryDescription { Duration = .82f, Syllables = 8 }, Context(SoundQualityMode.RealtimeHigh)),
        new MelodicEffectGenerator().Generate(new MelodicEffectDescription { Duration = .8f, Notes = 12, Tail = .7f }, Context(SoundQualityMode.RealtimeHigh)),
        new ComplexMagicGenerator().Generate(new ComplexMagicDescription { Duration = .75f, MotifNotes = 12, Afterglow = .8f }, Context(SoundQualityMode.RealtimeHigh))
    ];
    foreach (SoundGraphDefinition graph in graphs)
    {
        RenderedSound sound = OfflineRenderer.RenderUntilComplete(compiler.Compile(graph, format), format, 30);
        Assert(sound.Duration.TotalSeconds > 1, $"{graph.Id} did not render as a longer expressive effect.");
        Assert(sound.Samples.All(float.IsFinite), $"{graph.Id} rendered invalid samples.");
    }
}

static void FuzzGeneration()
{
    for (int i = 0; i < 30; i++)
    {
        float value = i / 29f;
        var context = Context((SoundQualityMode)(i % 4)) with { RootSeed = (ulong)(1000 + i), VariationIndex = i };
        SoundGraphDefinition impact = new ImpactGenerator().Generate(new ImpactDescription
        {
            MaterialA = (SoundMaterial)(i % Enum.GetValues<SoundMaterial>().Length),
            MaterialB = (SoundMaterial)((i * 7) % Enum.GetValues<SoundMaterial>().Length),
            Mass = value,
            Velocity = 1 - value,
            Breakage = value,
            Distance = value
        }, context);
        Assert(!new GraphValidator(Registry()).Validate(impact).HasErrors, $"Fuzz impact {i} was invalid.");
    }
}

static void Assert(bool condition, string message)
{
    if (!condition)
    {
        throw new InvalidOperationException(message);
    }
}

