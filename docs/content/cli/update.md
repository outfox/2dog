---
title: 2dog update
description: "Use 2dog update to match the project's packages to the CLI version you run."
tagline: "Preview package changes and update your game and its hosts."
---

# `2dog update`

Preview the package changes from the directory containing `project.godot`.
Commit or stash any tracked changes before applying the update. The tool
requires a clean working tree unless you pass `--allow-dirty`.

```bash
dnx 2dog update --dry-run
```

If the plan looks right, run `dnx 2dog update`. It aligns the managed
packages, native packages and `Godot.NET.Sdk` with the running tool. If
files changed, it runs `dotnet restore`.

## Moving to an older version

Running an [older tool](/cli/pinning) can downgrade all three sets of
packages. Newer companion packages such as Avalonia keep their versions.
When moving to an older Godot line, open the game in the matching editor
and check your scripts and assets.

## Command syntax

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

To target a specific release, [pin the tool version](/cli/pinning).
There is no `--to` flag. For unattended updates, see the
[global and output options](/dnx-2dog#global-options).

### Update workloads separately

You can update packages without the Android SDK or any .NET workloads.
For browser, Android, MAUI and iOS projects, the interactive tool may also
offer to run [`dotnet workload update`](https://learn.microsoft.com/dotnet/core/tools/dotnet-workload-update).
This updates all installed workloads for that SDK.

Use `--no-restore` to skip the offer. A dry run skips workload checks and
installation entirely.

## Change the .NET version

To keep your 2dog package versions, use [`dnx 2dog configure --dotnet 11`](/cli/configure#switch-the-net-version).
To update packages at the same time, use `dnx 2dog update --dotnet 11`.
Hosts can target the game's .NET version or a newer one.

The tool changes target frameworks, host SDK pins and Blazor's ASP.NET
Core packages. Browser hosts on .NET 11 use `Microsoft.NET.Sdk.WebAssembly`.

Check the root `global.json` separately. If its SDK can't build the new
target, 2dog tells you what to change and leaves the file alone. For MAUI,
update `TwoDogMauiVersion` manually.

## Examples

```bash
dnx 2dog update                            # update current project after committing
dnx 2dog update --dotnet 11                # move game and hosts to .NET 11
dnx 2dog update path/to/project --dry-run  # preview changes
dnx 2dog@:2dog-version: update             # align to a specific tool release
```
