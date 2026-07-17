# Changelog

All notable changes to Playroma Sound are documented here. The project follows semantic versioning from the first public repository release onward.

## Unreleased

### Added

- Public GitHub documentation and community-health files.
- Windows CI workflow, Dependabot configuration, issue templates, and pull-request template.

### Changed

- Consolidated historical implementation notes and build-fix logs into stable product documentation.
- Removed phase-oriented wording from user-visible editor text, demonstrations, validation messages, and example descriptions.

## 0.8.0 - 2026-07-17

### Added

- Universal procedural sound library with 31 generator families and 57 built-in presets.
- Hybrid synthesis node supporting conventional oscillators, FM, additive, wavetable, Karplus–Strong, modal, granular, formant, one-bit, and resonated-noise modes.
- Polyphonic multi-event tone sequencer and evolving procedural texture engine.
- Shared phrase, articulation, contour, rhythm, envelope, emotion, energy, condition, stereo, environment, and variation systems.
- Creature actions, combat, destruction, foley, movement, liquids, elemental energy, environments, machines, vehicles, science fiction, horror, cartoon, household, signals, crowds, transformations, abstract synthesis, and procedural action sequences.
- Expressive creature cries, melodic effects, complex magic, and cartridge-era handheld cry sequencing.
- Platform-neutral authoring model, visual graph editor, streaming-scene editor, analysis, profiling, autosave, project validation, and export.
- WASAPI playback host using NAudio and a WinForms authoring application.
- Versioned graph, streaming-scene, project, and export-profile formats with JSON Schemas.

### Security

- Realtime rendering paths use bounded queues and prepared buffers; disk recording and analysis are isolated from the device callback.
