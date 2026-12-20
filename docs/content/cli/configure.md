---
title: 2dog configure
description: "Choose how a 2dog host runs GDScript and how it builds and publishes your game."
tagline: "Preview a setting, try it on one host and undo it when you're done."
---

# `2dog configure`

Run `dnx 2dog configure` in the folder containing `project.godot`. Choose
a host to change how it runs or publishes your game. If you haven't
created a host yet, run [`dnx 2dog add`](/cli/add) first.

Changing precision affects the game and all hosts, even when you select
one host.

## Use the menu

1. Choose a host, or select `Project settings (all hosts)` to change precision.
2. Select a setting and choose its new value. For example, choose `GDScript`
   and then `IL` to see the options for compiled scripts.
3. Select `Review changes` to see which files 2dog will edit.
4. Confirm the changes to save them.

Before you save, reopen a setting and select `Undo change` to undo that
edit. Choose `Back (discard changes)` in the host menu to return to the
host list without saving.

## Configure a host from the command line

Run `dnx 2dog configure --show` to list your hosts. Use the folder name
it prints in place of `MyGame.2dog` below. You can also pass the host's
`.csproj` file. For Blazor, 2dog edits the client project.

To try compiled GDScript on the desktop host, check its current settings
and preview the changes.

```bash
dnx 2dog configure MyGame.2dog --show
dnx 2dog configure MyGame.2dog --gdscript il --dry-run
```

If the preview looks right, apply the change and run the game.

```bash
dnx 2dog configure MyGame.2dog --gdscript il
dotnet run --project MyGame.2dog -c Release
```

Use `--yes` to apply changes without a prompt. In scripts, `--json` also
skips prompts. Combine it with `--dry-run` to preview the planned actions
or with `--show` to read settings and overrides.

`--show` reports the settings for a Release build. If a value says
`requires MSBuild evaluation`, build the host to check it.

```bash
dnx 2dog doctor --build MyGame.2dog -c Release
```

## Choose how to run GDScript

| Mode | What the host does |
| --- | --- |
| `--gdscript native` | Runs your `.gd` files in Godot. This is the default. |
| `--gdscript contracts` | Runs scripts in Godot and generates C# interfaces for calling them. |
| `--gdscript il` | Generates the same interfaces and compiles supported scripts into a .NET assembly. |

In `contracts` and `il` modes, 2dog adds a project under `.2dog-scripts/`
next to the host's project file. Commit the new `.csproj` and the updated
host project together. MSBuild generates C# files under `obj/` when you
build. Keep editing the original `.gd` files in Godot.

Compiling to .NET intermediate language (IL) is experimental. The `Editor`
build configuration generates contracts only. Godot still runs `@tool`
scripts in the interpreter.

| Option | When to use it |
| --- | --- |
| `--include-addons true` | Include scripts under `addons/` in `contracts` or `il` mode. |
| `--fallback false` | Fail an IL build if any group of scripts needs the interpreter. |
| `--throw-errors true` | Let exceptions from compiled scripts reach the C# caller while debugging. |
| `--mir-jit true` | Enable the experimental [GDScript JIT](/configuration/new-tricks/gdscript-jit) for scripts Godot runs on desktop. |

By default, if the IL compiler can't compile a script, Godot interprets
it and any scripts that must run with it. For example, a base class and
its subclasses stay together. Look for `TDGD003` in the build output to
see which files fell back and why.

Compiled scripts use .NET garbage collection. Call `close()` on a file
before reading it back. Encrypted files keep writes in memory until you
close them. See the [GDScript package guide](https://github.com/outfox/2dog/tree/HEAD/twodog.gdscript)
for C# examples, error handling and export details.

## Build and publish

Use `--show` with a host to see which options it supports. Pass `false`
to turn off a switch.

| Option | Effect |
| --- | --- |
| `--variant debug` | Select the `debug`, `release` or, where supported, `editor` engine. |
| `--export-pack true` | Export a Godot pack when publishing a desktop or web host. |
| `--embed-pack true` | Include the exported pack in the desktop executable or macOS app bundle. |
| `--single-file true` | Bundle the managed desktop host into one file. |
| `--native-aot true` | Compile the host ahead of time with .NET NativeAOT. |
| `--wasm-aot true` | Compile managed assemblies to WebAssembly ahead of time. |
| `--web-threads true` | Enable multithreading for Web or Blazor. |

Embedding a pack requires pack export. Android and iOS build their own
packs. Choose either NativeAOT or single-file publishing. Both require
the `release` or `debug` engine.

For a threaded web build, first configure your server to send the
[cross-origin isolation headers](/hosts/web#multithreading).

```bash
dnx 2dog configure MyGame.web --web-threads true --wasm-aot true
```

## Change precision for the whole game

Use a matching double-precision Godot editor if you enable double
precision. The command updates the shared setting and package references
for the game and all hosts. Pass `false` to select single precision.

```bash
dnx 2dog configure --double-precision true
```

## Reset overrides

If your C# code uses generated interfaces, remove those calls before
disconnecting the scripts project. To disconnect it and keep the host's
other settings, run `dnx 2dog configure MyGame.2dog --gdscript native`.

A host reset removes all overrides that `configure` added to that host.
It disconnects the scripts project but leaves its files on disk and
preserves the MSBuild sections you wrote yourself.

```bash
dnx 2dog configure MyGame.2dog --reset
```

To restore inherited precision across the game and adjust the matching
packages, run `--reset` from the game folder without a host name.

```bash
dnx 2dog configure --reset
```
