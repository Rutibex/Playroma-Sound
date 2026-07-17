# Playroma Sound

Playroma Sound is a procedural audio engine, sound-design library, and Windows authoring application for C# and .NET. It can generate short effects, expressive creature cries, retro handheld sounds, layered action sequences, machines, ambiences, musical stingers, streaming scenes, and export-ready WAV files without requiring a sample library.

The engine is split into reusable platform-neutral libraries. The WinForms editor and NAudio/WASAPI adapter are isolated in Windows-specific projects.

## Highlights

- 31 semantic generator families and 57 built-in presets
- Deterministic generation from root, family, and variation seeds
- Visual sound graphs with reusable DSP nodes and serializable `.playsound` files
- Multi-event tone sequencing, FM, additive, wavetable, granular, modal, Karplus–Strong, formant, one-bit, pulse, and noise synthesis
- Original cartridge-era monster cries using pulse and LFSR command sequences
- Streaming `.playstream` scenes with buses, emitters, parameters, state machines, snapshots, spatial hooks, and voice management
- WinForms Sound Lab, graph editor, streaming-scene editor, analysis, profiling, project validation, autosave, and export
- Offline rendering and Windows WASAPI preview
- MIT licensed source with no bundled commercial samples or extracted game data

## Requirements

- .NET 10 SDK
- Windows 10 or later for the editor and WASAPI projects
- PowerShell 7 or Windows PowerShell for the convenience scripts

The platform-neutral libraries can be used on any platform supported by their target framework. Build and test the complete solution on Windows because it includes WinForms and WASAPI projects.

## Quick start

Clone the repository and run:

```powershell
.\Build.ps1
```

Launch the editor with the example project:

```powershell
.\RunEditor.ps1 .\content\PlayromaSoundExamples.playproject
```

Generate the included examples:

```powershell
.\GenerateExamples.ps1
```

## Generate and render a sound in C#

```csharp
using Playroma.Sound.Core.Audio;
using Playroma.Sound.Core.IO;
using Playroma.Sound.Core.Rendering;
using Playroma.Sound.Generators.Contracts;
using Playroma.Sound.Generators.Presets;
using Playroma.Sound.Graph.BuiltIns;
using Playroma.Sound.Graph.Compilation;

var format = new AudioFormat(sampleRate: 48_000, channels: 2, blockFrames: 512);
var context = new SoundGenerationContext
{
    RootSeed = 12345,
    FamilySeed = 67890,
    QualityMode = SoundQualityMode.RealtimeHigh
};

var preset = BuiltInPresetCatalog.GetRequired("handheld-cry.pocket-spark");
var graph = preset.Generate(context);
var compiler = new SoundGraphCompiler(BuiltInGraphRegistry.CreateDefault());
var rendered = OfflineRenderer.RenderUntilComplete(compiler.Compile(graph, format), format, 10);

WavWriter.Write("pocket-spark.wav", rendered, WavEncoding.Pcm16);
```

For generator-specific descriptions, deterministic variation families, graph serialization, streaming scenes, and runtime integration, see the [integration guide](docs/INTEGRATION.md).

## Repository layout

```text
src/
  Playroma.Sound.Core/          Audio primitives, nodes, rendering, and WAV output
  Playroma.Sound.Dsp/           Filters, dynamics, modulation, delays, and reverb
  Playroma.Sound.Graph/         Serializable graph definitions and compiler
  Playroma.Sound.Generators/    Semantic generators, presets, and mutation
  Playroma.Sound.Streaming/     Long-running sound scenes and realtime control
  Playroma.Sound.Analysis/      Realtime and offline analysis and profiling
  Playroma.Sound.Authoring/     Platform-neutral project/document services
  Playroma.Sound.NAudio/        Windows WASAPI adapter
  Playroma.Sound.WinForms/      Desktop authoring application
  *.Demo/                       Small executable examples

tests/                          Executable self-test projects
content/                        Example project, graphs, requests, scenes, and export profile
schemas/                        JSON Schemas for public file formats
docs/                           User, integration, architecture, and contributor documentation
```

## Documentation

- [Getting started](docs/GETTING_STARTED.md)
- [Editor guide](docs/EDITOR_GUIDE.md)
- [Integration guide](docs/INTEGRATION.md)
- [Architecture](docs/ARCHITECTURE.md)
- [Sound catalogue](docs/SOUND_CATALOG.md)
- [File formats](docs/FILE_FORMATS.md)
- [Classic handheld cries](docs/HANDHELD_CRIES.md)
- [Development guide](docs/DEVELOPMENT.md)
- [Originality and asset policy](docs/ORIGINALITY_AND_ASSETS.md)
- [FAQ](docs/FAQ.md)
- [Publishing and releases](docs/PUBLISHING.md)

## Project status

The current public release is **0.8.0**. The repository contains a large working engine and editor, but the public API and file formats should still be treated as pre-1.0. Compatibility migrations are included for existing graph and scene formats where implemented.

See [CHANGELOG.md](CHANGELOG.md) for release notes and [CONTRIBUTING.md](CONTRIBUTING.md) before submitting changes.

## Third-party dependency

The Windows playback adapter uses `NAudio.Wasapi` 2.3.0. NAudio is distributed under the MIT License. All other production projects are implemented within this repository using the .NET base class libraries.

## License

Playroma Sound is released under the [MIT License](LICENSE).

Copyright © 2026 Michael Robinson.
