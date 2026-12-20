---
title: 2dog configure
description: "Choose an existing host, set its build options and enable GDScript compilation."
tagline: "Manage host settings in MSBuild."
---

# `2dog configure`

Run `dnx 2dog configure` from the directory containing `project.godot`.
Choose a host or the project-wide settings. Pick the settings to change,
then select **Review changes** and confirm the plan. To undo one change,
open that setting again and choose **Undo change**. **Back** from a host
discards its pending changes and returns to the host list.

Run `dnx 2dog configure --show` to list the hosts and the command for
each one. A host shows the settings it supports. Choosing **IL** under
**GDScript** reveals the interpreter fallback and exception options.

You can also pass a host folder or its project file.

```sh
dnx 2dog configure BlockParty.2dog --show
dnx 2dog configure BlockParty.2dog --gdscript il --dry-run
dnx 2dog configure BlockParty.2dog --gdscript il --yes
dnx 2dog configure BlockParty.web --wasm-aot true --web-threads false
dnx 2dog configure --double-precision true
```

## Script execution

| Option | Effect |
| --- | --- |
| `--gdscript native` | Use Godot's GDScript runtime and detach the generated library |
| `--gdscript contracts` | Generate C# interfaces and proxies for native GDScript |
| `--gdscript il` | Generate contracts and compile supported gameplay scripts into a .NET assembly |
| `--fallback false` | Fail compilation when a group requires the interpreter |
| `--include-addons true` | Include addon scripts in generation |
| `--throw-errors true` | Propagate managed exceptions when debugging compiled scripts |
| `--mir-jit true` | Enable the experimental JIT for native scripts on supported desktop engines |

The contracts and IL modes create a library under the selected host's
`.2dog-scripts/` directory. Commit its project file and the host reference.
Normal builds generate the C# sources in `obj/`. The game keeps its original
`.gd` files. Editor configurations generate contracts only. Each host can
choose its own runtime. Blazor settings apply to the client project.

Compiled scripts use .NET garbage collection. Close file handles explicitly
before reading back a save. Encrypted files buffer data until `close()`.

## Build and publish

| Option | Scope |
| --- | --- |
| `--double-precision true` | Shared by the game and all hosts, including the native packages |
| `--variant debug` | Select `debug`, `release` or, where supported, `editor` |
| `--export-pack true` | Export a Godot pack on desktop or Web. Android and iOS package their own packs during the build. |
| `--embed-pack true` | Embed the exported desktop pack |
| `--single-file true` | Bundle the managed desktop host |
| `--native-aot true` | Publish with .NET NativeAOT where supported |
| `--wasm-aot true` | Enable Mono AOT for WebAssembly |
| `--web-threads true` | Enable threading for Web and Blazor. The server must supply COOP and COEP headers. |

Pass `false` to disable a switch. NativeAOT and single-file publishing are
mutually exclusive. Both require the release or debug engine variant.

Use `--show --json` to read the current Release settings and overrides.
The output includes only settings that apply to the selected host and
script mode. It flags expressions that need MSBuild evaluation.
Use `2dog doctor --build` to validate the build.

When changing settings, `--json` lists the actions and their status.
Add `--dry-run` to preview them without writing files.

## Reset overrides

```sh
dnx 2dog configure BlockParty.2dog --reset
dnx 2dog configure --reset
```

The first command removes the tool's host overrides and disconnects the
scripts project. The project file stays on disk. The second restores the
game's inherited precision and matching package references. Hand-written
property groups stay in place.
