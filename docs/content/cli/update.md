---
title: 2dog update
description: "Reference for 2dog update: bring a project's 2dog packages to the running tool's versions - arguments, options, examples."
tagline: "Learn how to bring your project's 2dog packages up to date."
---

# `2dog update`

Sets the project's managed 2dog packages, native packages, and `Godot.NET.Sdk` to the running tool's versions, then runs `dotnet restore` if any files changed. Running an older tool can downgrade all three; newer companion packages such as Avalonia keep their versions. When moving to an older Godot line, open the project in the matching editor and verify game code and assets.

Requires a clean Git working tree for tracked files unless `--allow-dirty` is passed.

```bash
2dog update [path] [options]
```

| Argument | Description |
|----------|-------------|
| `[path]` | Directory containing `project.godot`; defaults to the current directory |

## Options

| Option | Description |
|--------|-------------|
| `--dotnet <10\|11>` | Move the game, all hosts, and host `global.json` pins to that .NET version |
| `--dry-run` | Print the plan; change nothing |
| `--no-restore` | Skip the final `dotnet restore` and workload offers |
| `--allow-dirty` | Continue even if tracked Git files have uncommitted changes |
| `--install-wasm-tools` | Install missing `wasm-tools` for browser hosts |
| `--install-android-workload` | Install missing `android` workload for Android hosts |
| `--update-workloads` | Install missing host workloads, then run `dotnet workload update` for the project's SDK |

Also accepts the [global and output options](/dnx-2dog#global-options). There is no `--to` flag; [pin the tool version](/cli/pinning) instead.

Package updates do not require workloads or the Android SDK. When the project has hosts that use .NET workloads (browser, Android, MAUI, or iOS), interactive runs can offer [`dotnet workload update`](https://learn.microsoft.com/dotnet/core/tools/dotnet-workload-update), which updates all installed workloads for that SDK. `--no-restore` skips the offer; `--dry-run` never checks or changes workloads.

## Change the .NET version

The game's target framework defines the project's .NET version; hosts may target the same or a newer version, never an older one. `--dotnet` updates the target frameworks of the game and every host, host `global.json` SDK pins, and Blazor ASP.NET Core packages. .NET 11 browser hosts switch to `Microsoft.NET.Sdk.WebAssembly`. Root `global.json` is never edited; if its pin cannot build the new target, `2dog update` reports what to change. For MAUI hosts, update `TwoDogMauiVersion` manually.

## Examples

```bash
dnx 2dog update                            # update current project after committing
dnx 2dog update --dotnet 11                # move game and hosts to .NET 11
dnx 2dog update path/to/project --dry-run  # preview changes
dnx 2dog@:2dog-version: update             # align to a specific tool release
```
