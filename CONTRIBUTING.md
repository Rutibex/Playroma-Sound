# Contributing to Playroma Sound

Thank you for helping improve Playroma Sound.

## Before starting

For substantial features or file-format changes, open an issue first so the design and compatibility impact can be discussed. Small fixes can go directly to a focused pull request.

By contributing, you agree that your contribution may be distributed under the repository's MIT License and that you have the right to submit it.

## Development setup

1. Install the .NET 10 SDK.
2. On Windows, optionally install Visual Studio with the .NET desktop development workload.
3. Fork and clone the repository.
4. Create a branch from the default branch.
5. Run `./Build.ps1` before making changes.
6. Make the change and add or update self-tests.
7. Run `./Build.ps1` again before opening a pull request.

See [docs/DEVELOPMENT.md](docs/DEVELOPMENT.md) for architecture and testing rules.

## Pull-request expectations

A good pull request:

- solves one coherent problem;
- explains user-visible behaviour and architectural impact;
- includes tests for defects and new functionality;
- notes deterministic-output or file-format compatibility changes;
- updates relevant documentation and examples;
- contains no generated build output or unrelated formatting churn.

## Audio and intellectual-property requirements

Do not submit ripped game audio, commercial sample-library content, ROM data, extracted command tables, copyrighted music, or assets without a compatible licence. Procedural presets and hardware-inspired synthesis must use original parameter programs.

Read [docs/ORIGINALITY_AND_ASSETS.md](docs/ORIGINALITY_AND_ASSETS.md) before contributing audio-related content.

## Realtime code

Changes to render paths must remain bounded and should avoid allocations, locks, file I/O, parsing, logging, or UI callbacks after preparation. Explain any unavoidable realtime cost in the pull request.

## Style

Follow `.editorconfig`, nullable annotations, existing naming conventions, and project dependency boundaries. Compiler warnings are treated as errors.

## Reporting security problems

Do not open a public issue for a vulnerability. Follow [SECURITY.md](SECURITY.md).
