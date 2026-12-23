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

1. Choose a host, or select `Project settings (all hosts)` to change precision or the .NET version.
2. Select a setting and choose its new value. For example, choose `GDScript`
   and then `IL` to see the options for compiled scripts.
3. Select `Review changes` to see which files 2dog will edit.
4. Confirm the changes to save them.

In long menus, type part of a setting's name to jump to it. A star
marks an unsaved change. The row shows the new value beside the old one.
Reopen a setting and select `Undo change` to undo that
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

`--show` reports Release settings by default. Use `--configuration` (or
`-c`) to inspect another build. Host overrides apply across build
configurations. If a value says
`requires MSBuild evaluation`, build the host to check it.

```bash
dnx 2dog configure MyGame.2dog --show -c Debug
dnx 2dog doctor --build MyGame.2dog -c Release
```

## Switch the .NET version

From the game folder, preview the switch and check the list of files.

```bash
dnx 2dog configure --dotnet 11 --dry-run
dnx 2dog configure --dotnet 11
```

This retargets the game, all hosts, Blazor clients and attached scripts
projects. It also matches the shared ASP.NET Core version to the target.
Your 2dog and Godot package versions stay in place. Use `--dotnet 10` to
switch back. Resetting host settings or precision keeps the .NET target.

Install the matching SDK and any workloads your hosts need. The command
updates SDK pins in unchanged 2dog `global.json` templates. It leaves
custom pins alone and warns if they block the new target. For MAUI,
check `TwoDogMauiVersion` before building. To update 2dog packages at the
same time, see [`2dog update`](/cli/update).

## Choose how to run GDScript

| Mode | What the host does |
| --- | --- |
| `--gdscript native` | Runs your `.gd` files in Godot. This is the default. |
| `--gdscript contracts` | Runs scripts in Godot and generates C# interfaces for calling them. |
| `--gdscript il` | Generates the same interfaces and compiles supported scripts into a .NET assembly. |

If you used the experimental MIR JIT, remove `TwoDogGDScriptJIT` from your
project. The `debug` and `release` engines no longer include the JIT; the
`editor` variant still accepts `--jit`. Godot interprets your scripts by
default. You can still opt into IL compilation at build time.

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
| `--auto-import false` | Skip the host's automatic asset import on build. |
| `--require-import true` | Fail the build if no importer is available. |
| `--force-import true` | Run the importer even when the inputs haven't changed. |
| `--export-pack true` | Export a Godot pack when publishing a desktop or web host. |
| `--export-compiled true` | Use the IL compiler's script manifest when exporting the game pack. |
| `--export-preset "Windows Desktop"` | Select a preset from `export_presets.cfg`. Use `auto` to let the target platform decide. |
| `--bake-shaders forward_plus,mobile` | Choose one or more of `forward_plus`, `mobile` and `gl_compatibility`. Use `auto` for platform defaults or `none` to skip baking. Enable shader baking in the preset first. |
| `--embed-pack true` | Include the exported pack in the desktop executable or macOS app bundle. |
| `--self-contained true` | Include the .NET runtime in a desktop publish. |
| `--trim true` | Remove unused managed code. Test code that loads types through reflection. |
| `--ready-to-run true` | Precompile managed code for faster desktop startup. |
| `--single-file true` | Bundle the managed desktop host into one file. |
| `--native-aot true` | Compile the host ahead of time with .NET NativeAOT. |
| `--wasm-aot true` | Compile managed assemblies to WebAssembly ahead of time. |
| `--web-threads true` | Enable multithreading for Web or Blazor. |
| `--web-heap 256MB` | Start with 64, 128, 256, 512 or 1024 MB of WebAssembly memory. |
| `--web-symbols true` | Emit a native symbol map for stack traces. |
| `--web-strip-maps true` | Remove JavaScript source maps. |
| `--web-size-manifest true` | Write a manifest of bundle sizes. |
| `--web-precompress true` | Compress large files before deployment. |
| `--web-formats both` | Write Brotli (`br`), gzip (`gz`) or `both`. |
| `--web-level optimal` | Choose `fastest`, `optimal`, `smallestsize` or `nocompression`. |
| `--web-keep-originals false` | Drop uncompressed files. Keep gzip enabled so the web shell can inflate them. |
| `--gdextensions true` | Package native libraries on Android, link them on iOS, or export the symbols they use on the web. |
| `--android-signing true` | Use 2dog's Android signing defaults. Leave credentials in your build environment. |
| `--test-thread true` | Run xUnit Godot collections on the engine thread. |
| `--fail-on-errors true` | Fail xUnit tests on unexpected Godot errors and warnings. |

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
