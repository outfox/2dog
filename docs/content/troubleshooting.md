---
title: Troubleshooting
description: "Learn what 2dog's exit codes and errors mean, how the tool behaves in CI and pipes, and how to fix restore, build and runtime problems."
tagline: "Learn how to fix common problems with 2dog, .NET and Godot."
---

# Troubleshooting

What's up, ~~dog~~ doc?

![Illus. Diego Rago: a white anthro dog in a hacker hoodie faceplanting in front of their robot dog](img/2dog-trouble.png)

Start by running [`dnx 2dog doctor`](/cli/doctor) in your project – it diagnoses machine and project issues, applies safe fixes, and explains recognized build failures:

```bash
dnx 2dog doctor --build        # build and explain failures
dnx 2dog doctor --log <file>   # explain an existing build or restore log
```

For CLI exit codes, JSON/plain output flags, and non-interactive CI/pipe behavior, see [Exit codes](/dnx-2dog#exit-codes) and [Output](/dnx-2dog#output).

## A plan stopped half-way

`dnx 2dog new`, `add`, and `update` apply steps sequentially with no rollback. On failure, the CLI reports `error: step N/M failed: ...` followed by a `note:` listing completed and remaining steps. Fix the underlying cause (such as a locked or read-only file) and rerun the same command – existing files are skipped unless you pass `--force`.

## `dotnet restore` failed

The CLI reports the failure, explains recognized errors, keeps already-written files, and exits with code `2`. Common causes:

- **`NETSDK1147` / `wasm-tools`:** install the browser workload with `dotnet workload install wasm-tools`.
- **`NETSDK1147` / `android`:** install the Android workload (`dotnet workload install android`), Android SDK, and JDK 17.
- **`NU1101` / `NU1102` (missing `2dog.*` version):** the pinned version is unavailable or `nuget.config` hides nuget.org. Run `dnx 2dog update` to align with the running tool's versions.
- **`NU1213`:** a project references the `2dog` CLI tool package; reference `2dog.engine` instead.

After fixing the cause, rerun `dotnet restore` (or pass a saved restore log to `dnx 2dog doctor --log <file>`).

## "dotnet not found"

Add the directory containing `dotnet` to `PATH`, or set `DOTNET_HOST_PATH` to the full `dotnet` executable path.

## Godot cannot load `System.Runtime` (NixOS and pinned runtimes)

After `dnx 2dog add`, opening the project in a stock Godot editor may fail with:

```text
System.IO.FileNotFoundException: Could not load file or assembly
'System.Runtime, Version=10.0.0.0, Culture=neutral, PublicKeyToken=b03f5f7f11d50a3a'.
.NET: Failed to load project assembly.
```

`dnx 2dog add` targets `net10.0` for 2dog's binding packages. Even when `dotnet --list-sdks` shows .NET 10, the Godot editor loads its host runtime independently and fails if a wrapper or launcher pins an older .NET runtime.

- **NixOS:** Nixpkgs' `godot-mono` wrapper pins its own SDK ([`common.nix`](https://github.com/NixOS/nixpkgs/blob/master/pkgs/development/tools/godot/common.nix)). Override it in `environment.systemPackages` or `home.packages`:

  ```nix
  (pkgs.godot-mono.overrideAttrs {
    dotnet-sdk = pkgs.dotnet-sdk_10;
  })
  ```

  Apply your Nix config, fully close Godot (running editors keep the old runtime), reopen the project, and rebuild.
- **Other launchers:** check `DOTNET_ROOT` and `PATH` in the launcher's environment so Godot loads a runtime compatible with your game's target framework, then restart the editor.

The same mismatch can recur whenever a game targets a newer .NET version than the runtime loaded by the editor.

## Emscripten `emcc` cannot find an existing file (Windows path limit)

Browser publishes on Windows can fail during native linking:

```text
emcc : error ../../../../../../../../Program Files/dotnet/packs/Microsoft.NET.Runtime.Emscripten.3.1.56.Sdk.win-x64/...: No such file or directory
BrowserWasmApp.targets(522,5): error MSB3073: The command "emcc ..." exited with code 1.
```

Emscripten builds system libraries inside a [writable cache](/configuration/web#properties) using relative source paths that exceed Windows' 260-character limit. Enable [Windows long paths](https://learn.microsoft.com/windows/win32/fileio/maximum-file-path-limitation) and publish again (`dnx 2dog doctor` checks this as `env.long-paths`).

## Mixed Godot bindings (`TDG001`–`TDG005`)

When building a 2dog host, the game's Godot SDK and binding packages must match the host's Godot version. (Stock Godot editor builds and exports continue using the editor's own SDK bindings.)

| Code | Cause | Fix |
|------|-------|-----|
| `TDG001` | A dependency targets a different Godot version | Align the dependency or `Godot.NET.Sdk` with the engine's Godot version |
| `TDG002` | `GodotSharpEditor` without `2dog.godotsharp.editor` | Reference `2dog.godotsharp.editor` at the engine version; remove stock packages/HintPaths |
| `TDG003` | A referenced `GodotSharp` assembly is not 2dog's | Remove the conflicting reference/HintPath and rebuild against `2dog.godotsharp` |
| `TDG004` | Core and editor binding package versions differ | Pin all `2dog.*` binding packages to one version |
| `TDG005` | An editor export build found no stock `GodotSharp` | Build the game with `Godot.NET.Sdk` |

## The Godot editor holds a file

Errors like `could not rename ...` or `the file is in use` usually mean another process locked a project file (on Windows, the Godot editor locks the game `.csproj` and its build outputs while open). Close Godot and any IDE holding the solution, then retry.
