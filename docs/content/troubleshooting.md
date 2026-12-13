---
title: Troubleshooting
description: "Diagnose 2dog build, restore and startup failures by error message or code."
tagline: "Find a fix in your build log or check your setup with 2dog doctor."
---

# Troubleshooting

In the folder containing `project.godot`, choose the
[`2dog doctor` command](/cli/doctor) that matches the problem.

| What you need | Command |
| --- | --- |
| Check your setup and choose repairs | `dnx 2dog doctor` |
| Explain a saved log without rebuilding | `dnx 2dog doctor --log build.log` |
| Reproduce a failed solution build | `dnx 2dog doctor --build` |
| Check a Web host that the solution build skips | `dnx 2dog doctor --build MyGame.web -c Release` |

For a publish error, pass the saved publish log to `--log`. The
`--build` option runs `dotnet build`, which can succeed even when a
later publish step fails.

![Illus. Diego Rago: a white anthro dog in a hacker hoodie faceplanting in front of their robot dog](img/2dog-trouble.png)

## A command stopped halfway {#a-plan-stopped-half-way}

If `new`, `add` or `update` reports `error: step N/M failed`, read the
following `note:` to see which steps finished. Fix the problem, such as a
locked file, then run the same command again.

Completed changes stay on disk. The tool skips existing files unless you
pass `--force`, which can overwrite them.

## `dotnet restore` failed

A failed restore leaves the generated files in place and returns exit code
`2`. Find the error code in the restore log. After fixing the problem,
run `dotnet restore` again.

### NETSDK1147: missing workload

Install the workload named in the error. Browser builds need `wasm-tools`.

```bash
dotnet workload install wasm-tools
```

For Android, run `dotnet workload install android`. Check that you also
have the [Android SDK and JDK 17](/hosts/android#requirements).

### NU1101 or NU1102: package missing

If the missing package starts with `2dog.`, check whether `nuget.config`
allows nuget.org. If the pinned version is unavailable, run
[`dnx 2dog update`](/cli/update) to use the running tool's versions.

### NU1213: tool used as a library

In the host's `.csproj`, reference `2dog.engine`. The `2dog` package is
the CLI tool.

## "dotnet not found"

Add the directory containing `dotnet` to `PATH`, or set
`DOTNET_HOST_PATH` to the full path of the `dotnet` executable.

## Godot cannot load `System.Runtime` (NixOS and pinned runtimes)

If the official editor shows this error after `dnx 2dog add`, check which
.NET runtime the editor loads.

```text
System.IO.FileNotFoundException: Could not load file or assembly
'System.Runtime, Version=10.0.0.0, Culture=neutral, PublicKeyToken=b03f5f7f11d50a3a'.
.NET: Failed to load project assembly.
```

A .NET 10 game needs a compatible
runtime in the editor even when `dotnet --list-sdks` shows .NET 10 in your
terminal. A launcher or wrapper can pin an older runtime.

Check `DOTNET_ROOT` and `PATH` in the launcher's environment. After fixing
them, fully close Godot, reopen the project and rebuild.

### NixOS

The [Nixpkgs wrapper](https://github.com/NixOS/nixpkgs/blob/master/pkgs/development/tools/godot/common.nix)
for `godot-mono` pins its own SDK. For a .NET 10 game, override the SDK
in `environment.systemPackages` or `home.packages`.

```nix
(pkgs.godot-mono.overrideAttrs {
  dotnet-sdk = pkgs.dotnet-sdk_10;
})
```

Apply your Nix configuration and restart Godot before rebuilding.

## Emscripten `emcc` cannot find an existing file (Windows path limit)

On Windows, look for a long relative path in the publish log.

```text
emcc : error ../../../../../../../../Program Files/dotnet/packs/Microsoft.NET.Runtime.Emscripten.3.1.56.Sdk.win-x64/...: No such file or directory
BrowserWasmApp.targets(522,5): error MSB3073: The command "emcc ..." exited with code 1.
```

Run `dnx 2dog doctor` and look for `env.long-paths`. Enable
[Windows long paths](https://learn.microsoft.com/windows/win32/fileio/maximum-file-path-limitation)
and publish again.

The file can exist even when the error says it's missing. Emscripten
builds libraries in a [writable cache](/configuration/web#properties)
where relative paths can exceed the 260-character Windows limit.

## Mixed Godot bindings (`TDG001`–`TDG005`)

For a 2dog host, match the game's SDK and bindings to the host's Godot
version. Stock editor builds and exports still use the editor's bindings.

| Code | Conflict | Fix |
|------|-------|-----|
| `TDG001` | A dependency targets a different Godot version | Align the dependency or `Godot.NET.Sdk` with the engine's Godot version |
| `TDG002` | `GodotSharpEditor` without `2dog.godotsharp.editor` | Replace stock packages or `HintPath` entries with `2dog.godotsharp.editor` at the engine version |
| `TDG003` | A referenced `GodotSharp` assembly is not 2dog's | Replace the reference or `HintPath` with `2dog.godotsharp` |
| `TDG004` | Core and editor binding package versions differ | Pin all `2dog.*` binding packages to one version |
| `TDG005` | An editor export build found no stock `GodotSharp` | Build the game with `Godot.NET.Sdk` |

## The Godot editor holds a file

Close Godot and any IDE that has the solution open, then retry. On Windows,
the editor locks the game's `.csproj` and its build outputs. You may see
`could not rename` or `the file is in use`.

## Troubleshooting in CI

See [exit codes](/dnx-2dog#exit-codes) to interpret a failed step and
[CLI output](/dnx-2dog#output) to capture diagnostics or JSON in a script.

If you're still stuck, ask on [Discord](https://discord.gg/GAXdbZCNGT)
or [open an issue on GitHub](https://github.com/outfox/2dog/issues).
