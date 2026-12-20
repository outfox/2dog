---
title: 2dog doctor
description: "Check a project, diagnose build errors and choose repairs with 2dog doctor."
tagline: "Find out why a host failed to build and choose which fixes to apply."
---

# `2dog doctor`

Run `dnx 2dog doctor` from your game directory to check the project and
your machine without building. In a terminal, you can review the findings
and choose which fixes to apply.

If you have a build log, skip the checks and ask the tool to explain the
failure. It prints the matching line and a suggested fix for errors it
recognizes.

```bash
dnx 2dog doctor --log build.log
```

To reproduce an error in a particular host, build just that project.

```bash
dnx 2dog doctor --build MyGame.web -c Release
```

## Command syntax

```bash
2dog doctor [path] [options]
```

| Argument | Description |
|----------|-------------|
| `[path]` | Folder containing `project.godot` (defaults to the current folder) |

## Options

| Option | Description |
|--------|-------------|
| `--fix` | Apply safe fixes, then re-check |
| `--fix-all` | Also apply announced fixes, including required workloads for the selected build |
| `--install-wasm-tools` | Install missing `wasm-tools` for browser hosts, then re-check |
| `--install-android-workload` | Install missing `android` workload for Android hosts, then re-check |
| `--build [target]` | Run `dotnet build` on the solution or a host folder/project and explain known failures |
| `-c, --configuration <Cfg>` | Configuration for variant checks and `--build` (default `Debug`) |
| `--log <file>` | Explain an existing build, restore, or runtime log without running checks (`-` reads stdin) |
| `--ignore <id>` | Skip a finding by [check ID](#checks). Repeat to skip more than one. |
| `--strict` | Return exit code `3` if warnings remain |
| `--offline` | Skip the nuget.org check for a newer tool |
| `--list-checks` | Print every check and log signature |

Also accepts the [global and output options](/dnx-2dog#global-options). `-v` includes passed checks.

### Choose which fixes to apply

Use `--fix` for safe repairs. To include changes such as installing required
workloads, select them in the interactive checklist or pass `--fix-all`.
Before migrating a solution to `.slnx`, the tool saves a `.sln.old` backup.

A missing toolchain is informational until you build a host that needs it.
For example, a solution build can skip a mobile host, but an explicit build
of that host checks its workload. Use `--install-wasm-tools` or
`--install-android-workload` to install a workload without building.

For complex MSBuild conditions, use `--build`. Without a build the tool
can check literal values and simple conditions on `Configuration`.

## Exit codes

| Code | Meaning |
|------|---------|
| `0` | No errors remain (warnings allowed unless `--strict`) |
| `2` | Doctor could not run (missing `project.godot`, unreadable files) |
| `3` | Errors remain (warnings too under `--strict`), `--build` failed, or `--log` matched a problem |

## Examples

```bash
dnx 2dog doctor                                         # check and pick fixes interactively
dnx 2dog doctor --fix                                   # apply safe fixes unattended
dnx 2dog doctor --build MyGame.web -c Release           # build one host and explain failures
dnx 2dog doctor --build MyGame.web/MyGame.web.csproj    # project path also works
dnx 2dog doctor --log build.log                         # explain an existing log
dotnet build 2>&1 | dnx 2dog doctor --log -             # explain a piped log
dnx 2dog doctor --json --strict > doctor.json           # CI: exit 3 on any warning
```

To read the summary from the saved report, run
`jq '.doctor.summary' doctor.json`. Check the exit code of `doctor` in
your CI job before running another command.

## Checks

To suppress a finding, pass its stable ID to `--ignore`. For example,
`dnx 2dog doctor --ignore env.godot4` skips the VS Code editor path check.

### Environment

| Id | Passes when |
|----|-------------|
| `env.dotnet-sdk` | Installed .NET SDK supports the project's newest target framework |
| `env.global-json` | Root `global.json` pin is satisfied by an installed SDK |
| `env.wasm-tools` | `wasm-tools` is available for selected browser builds (otherwise optional) |
| `env.long-paths` | Windows long paths are enabled when a browser host exists |
| `env.maui-workload` | MAUI workloads are available for selected MAUI builds |
| `env.android-workload` | `android` workload is available for selected Android builds (otherwise optional) |
| `env.android-sdk` | Android SDK paths and components exist for selected Android builds (otherwise optional) |
| `env.ios-workload` | `ios` workload is available for selected iOS builds (otherwise optional) |
| `env.xcode` | Xcode with iOS platform is installed on macOS (informational elsewhere) |
| `env.qt-toolchain` | CMake, Ninja, and a C++ compiler exist for selected Qt builds (otherwise optional) |
| `env.host-platform` | Current OS and architecture have 2dog native packages |
| `env.godot4` | `GODOT4` points to an existing Godot executable for IDE debugging |
| `env.overrides` | `GODOTSHARP_DIR` and other layout overrides point to valid targets |
| `env.packages-restored` | Engine, tools, and native packages are in the NuGet cache |

### Layout

| Id | Passes when |
|----|-------------|
| `layout.load-problems` | Every project file parses cleanly |
| `layout.game-csproj` | Game `.csproj` exists at the project root |
| `layout.assembly-name` | `project.godot` sets `assembly_name` and the `.csproj` matches it |
| `layout.multiple-root-csproj` | Single `.csproj` at root, or `assembly_name` disambiguates it |
| `layout.spaced-name` | .NET project name contains no whitespace |
| `layout.root-build-targets` | `Directory.Build.targets` provides the deep-clean target |
| `layout.root-build-props` | `Directory.Build.props` defines shared package versions |
| `layout.root-global-json` | `global.json` pins a compatible SDK and exists when a browser host is present |
| `layout.test-runner` | Test hosts and `global.json` select `Microsoft.Testing.Platform` |

### Game project {#game-csproj}

| Id | Passes when |
|----|-------------|
| `game.sdk` | Game `.csproj` uses `Godot.NET.Sdk` |
| `game.sdk-mismatch` | `Godot.NET.Sdk` matches the Godot line of `2dog.engine` |
| `game.target-framework` | Game `.csproj` targets `net10.0` or `net11.0` |
| `game.properties` | `EnableDynamicLoading` and `AllowUnsafeBlocks` are enabled |
| `game.bindings` | Game `.csproj` references `2dog.godotsharp` |
| `game.default-item-excludes` | All host folders are excluded from default compile globs |

### Hosts

| Id | Passes when |
|----|-------------|
| `host.gdignore` | Every host folder contains `.gdignore` |
| `host.project-reference` | Every `ProjectReference` points to an existing project |
| `host.godot-project-dir` | `GodotProjectDir` points to the Godot project |
| `host.variant` | `TwoDogVariant` / `TwoDogWebVariant` is supported on the host platform |
| `host.gdscript` | The scripts project points to the game and its packages match the game's precision |
| `host.buildtype-deprecated` | Deprecated `TwoDogBuildType` property is absent |
| `host.publish-aot` | No WinForms, REPL, Qt, browser, or Blazor host enables `PublishAot` |
| `host.publish-singlefile` | No REPL host enables `PublishSingleFile` |
| `host.webxr-threads` | WebXR hosts do not enable `WasmEnableThreads` |
| `host.web-threads-shared` | Each Web and Blazor host sets its own `WasmEnableThreads` |
| `host.target-framework` | No host targets an older .NET version than the game |
| `host.global-json-band` | Host `global.json` pins an SDK that can build the host |
| `host.blazor-sdk` | No `net10.0` Blazor host `global.json` rolls forward to a .NET 11 SDK |
| `host.duplicate-analyzers` | Hosts referencing the game strip duplicate Godot analyzers |
| `host.app-manifest` | Declared `app.manifest` exists |
| `host.web-props-shim` | Browser hosts chain to root `Directory.Build.props` |
| `host.web-global-json` | Browser hosts include their own `global.json` |
| `host.trimmer-root` | Browser hosts root the game assembly for the trimmer |
| `host.engine-reference` | Hosts using a precision-neutral 2dog package reference `2dog.engine` |
| `host.blazor-client` | Blazor client project exists and publishes `2dog.engine` |
| `host.blazor-launch-settings` | Blazor hosts include a Development `launchSettings.json` |
| `host.windows-only` | Windows-only hosts are noted on non-Windows platforms |
| `host.qt-dir` | Qt hosts outside `win-x64` point `QtDir` to a Qt 6 install |

If `host.gdscript` fails, check the `.csproj` in the host's
`.2dog-scripts/` folder. `GodotProjectDir` must point to the folder
containing `project.godot`. A double-precision game needs both
`2dog.engine.double` and `2dog.gdscript.double`. If the file is missing,
restore it from version control or run [`2dog configure`](/cli/configure)
again with the host's original GDScript mode.

### Solution

| Id | Passes when |
|----|-------------|
| `sln.exists` | A solution exists at the project root |
| `sln.multiple` | Exactly one solution contains the game project |
| `sln.legacy-format` | Solution uses `.slnx` format |
| `sln.contains-game` | Solution lists the game project |
| `sln.contains-hosts` | Solution lists every host project |
| `sln.build-exclusions` | Browser, Android, MAUI, iOS, WinUI, and Qt hosts are excluded from plain solution builds |

### Versions

If you see `ver.custom-versions` for a [custom fork](/godot-forks), check
GDExtension compatibility yourself. The tool compares the full package
labels and checks the numeric Godot version, but skips comparisons with
public releases.

For 2dog's own Godot prereleases, the tool also checks the native package
and `Godot.NET.Sdk` labels as it does for stable releases.

| Id | Passes when |
|----|-------------|
| `ver.managed-elsewhere` | Versions from custom properties are noted without checking |
| `ver.props-invalid` | `TwoDog*` versions in `Directory.Build.props` are valid version strings |
| `ver.custom-versions` | Custom versions receive best-effort checks without release upgrade advice |
| `ver.literal-versions` | Host `.csproj` files read versions from shared properties |
| `ver.twodog-consistent` | All 2dog packages share the same version |
| `ver.twodog-outdated` | 2dog packages match this tool's version |
| `ver.twodog-newer` | Project packages are not newer than this tool |
| `ver.natives` | Native packages are exact-pinned on the engine's Godot line |
| `ver.godot-line-consistent` | `TwoDogGodotVersion` matches the game's `Godot.NET.Sdk` |
| `ver.godotsharp-editor` | `GodotSharpEditor` in test hosts matches `Godot.NET.Sdk` |
| `ver.companions` | Companion packages (such as Avalonia) have consistent versions |
| `ver.tool-latest` | Newer `2dog` tool release on nuget.org is reported |

### Presets

| Id | Passes when |
|----|-------------|
| `preset.file` | `export_presets.cfg` exists |
| `preset.web` | `Web` preset exists when a browser host exists |
| `preset.android` | Android export preset (`Android` by default) exists unless shipping a pre-exported `.pck` |
| `preset.ios` | iOS export preset (`iOS` by default) exists unless shipping a pre-exported `.pck` (warning for MAUI off macOS) |
| `preset.desktop` | Per-OS desktop presets exist |

### Godot settings

| Id | Passes when |
|----|-------------|
| `godot.features-line` | `config/features` matches the SDK's Godot line |
| `godot.xr-shaders` | WebXR hosts enable `xr/shaders/enabled.web` |
| `godot.import-stamp` | Project has been imported at least once |

## Log signatures

For each failure that `--build` or `--log` recognizes, you get a title,
the matching log line and a suggested command. Look below those matches
for errors the tool couldn't identify.

| Id | Failure |
|----|---------|
| `build.variant-invalid` | `TwoDogVariant` is not `release`, `debug`, or `editor` |
| `build.buildtype-deprecated` | Deprecated `TwoDogBuildType` property is set |
| `build.publish-aot` | `PublishAot` does not support the `editor` variant |
| `build.publish-singlefile` | `PublishSingleFile` does not support the `editor` variant |
| `build.godot-sdk-mismatch` | `Godot.NET.Sdk` and `2dog.engine` are on different Godot lines |
| `build.no-import-capability` | No import capability (`2dog.<rid>.editor` and `2dog.tools` missing) |
| `build.import-required` | `TwoDogRequireImport=true` without import capability |
| `build.desktop-preset-missing` | Desktop export preset missing from `export_presets.cfg` |
| `build.web-preset-missing` | `Web` export preset missing from `export_presets.cfg` |
| `build.no-export-capability` | No export capability (`2dog.<rid>.editor` and `2dog.tools` missing) |
| `build.web-payload-missing` | Browser natives (`2dog.browser-wasm`) are not restored |
| `build.native-missing` | Native `libgodot` for this platform was not found |
| `build.nu1213` | `2dog` tool package referenced as a library |
| `build.package-not-found` | Package version missing from feeds |
| `build.version-conflict` | Conflicting package versions across the solution |
| `build.msb3277-godotsharp` | Two `GodotSharp` versions meet in one build |
| `build.wasm-tools-missing` | `wasm-tools` workload is not installed |
| `build.android-workload-missing` | `android` workload is not installed |
| `build.sdk-too-old` | Installed .NET SDK is too old for the project's target framework |
| `build.global-json-unresolved` | No installed SDK satisfies `global.json` |
| `build.godot-sdk-not-found` | `Godot.NET.Sdk` version could not be downloaded |
| `build.il1035` | Trimmer cannot see a root assembly |
| `build.export-failed` | Godot `.pck` export failed |
| `build.godotplugins-missing` | `GodotPlugins.dll` not found at runtime |
| `build.native-variant-missing` | Native library for `TwoDogVariant` missing at runtime |
| `build.variant-fallback` | Engine fell back to another native variant |
| `build.host-leak` | Host sources compile into the game assembly |
