---
title: Environment Variables
description: "Environment variables for 2dog debugging, diagnostics, CLI output, assembly loading, and Android builds."
tagline: "Learn which environment variables help you debug and diagnose 2dog."
---

# Environment Variables

Set these variables in the environment that starts the host or CLI.
Leave diagnostic switches unset during normal runs.

## Debugging and diagnostics

To collect native Godot logs for a test run, choose a directory. The host
creates it if necessary and writes one `godot-<pid>-<fixture>.log` file per
xUnit or NUnit fixture.

```bash
TWODOG_GODOT_LOG_DIR=./godot-logs dotnet test --project MyGame.xunit
```

### Trace a Windows window

If the game stalls after you minimize or restore it, give each process
its own log file. In PowerShell, set the path before launching the host.

```powershell
$env:TWODOG_LIFECYCLE_LOG = "./window-lifecycle.log"
dotnet run --project MyGame.2dog
```

The log records window activation, minimize and restore messages, Godot
window signals and a heartbeat from the game loop. The logger flushes
once a second even if the engine thread stalls.

### Diagnose Avalonia rendering

Set `TWODOG_AVALONIA_DIAG` to exactly `1`. Look for `2DOG_GPU:` in standard
output and, on Linux, `2DOG_EGL:`. On Windows set `OutputType` to `Exe`
so you can see the console.

### GDScript JIT

Set `GODOT_GDSCRIPT_MIR_JIT=0` to disable the [desktop GDScript JIT](./new-tricks/gdscript-jit)
even if the host passes `--jit`. Scripts compiled into a .NET assembly
still run in .NET.

To find out why a function stayed in the interpreter, enable the JIT and
set `GODOT_GDSCRIPT_MIR_JIT_TRACE=1`. Remove the variable to stop logging.

### Select the editor for VS Code

Set `GODOT4` to the Godot .NET executable used by the generated C# launch
configuration. On Windows, select the main `mono` executable rather than
`_console.exe`. Run [`2dog doctor`](/cli/doctor) to check the path.

Import and pack export ignore `GODOT4` and `GODOT_EDITOR`. To change the
editor for those operations, set the [`GodotEditor` project property](/import-tool#properties).

## CLI output and automation

Use these settings to control the [`2dog` CLI](/dnx-2dog#output) in a
terminal or build script.

| Variable | Enabling value | Effect |
| --- | --- | --- |
| `TWODOG_ACCESSIBLE` | Any non-empty value except `0` or `false` | Numbered prompts and static progress instead of lists/spinners (same as `--accessible`) |
| `NO_COLOR` | Any non-empty value, including `0` | Disables colors (same as `--no-color`) |
| `CLICOLOR_FORCE`, `FORCE_COLOR` | Any non-empty value except `0` or `false` | Forces colors on redirected output; overridden by `NO_COLOR`, `--no-color`, and plain mode |
| `TERM` | `dumb` (case-insensitive) | Plain output without ANSI sequences and accessible prompts (same as `--plain`) |
| `CI` | Any non-empty value except `0` or `false` | Disables interactive prompts and animated progress |

The CLI ignores capitalization when it checks for `false`. It applies
the same rule as `CI` to `GITHUB_ACTIONS`, `TF_BUILD`, `GITLAB_CI`,
`TEAMCITY_VERSION`, `BUILD_NUMBER`, `JENKINS_URL`, `BUILDKITE`, `CIRCLECI`,
`TRAVIS` and `APPVEYOR`.

## Godot assembly paths

Leave the assembly paths unset. 2dog chooses them for each host. To
load your game assembly from a different folder, set
[`Engine.ProjectAssemblyDir`](/api/engine#projectassemblydir).

If [`2dog doctor`](/cli/doctor) reports `env.overrides`, check for
`GODOTSHARP_DIR` (the folder containing `GodotPlugins.dll`),
`GODOT_TOOLS_DIR` and `GODOT_PROJECT_ASSEMBLY_DIR`.

## .NET and Android tooling

| Variable | Value | Effect |
| --- | --- | --- |
| `DOTNET_HOST_PATH`, `DOTNET_ROOT`, `PATH` | See [.NET environment variables](https://learn.microsoft.com/dotnet/core/tools/dotnet-environment-variables) | Search order the CLI uses to locate `dotnet` for child commands |
| `AndroidSdkDirectory` | Android SDK path | First explicit SDK location checked by `2dog new`, `add` (Android/MAUI), and `doctor`, and used by .NET for Android |
| `ANDROID_HOME`, `ANDROID_SDK_ROOT` | Android SDK path | Fallback SDK locations checked in order; see [Android environment variables](https://developer.android.com/tools/variables) |
| `ANDROID_USER_HOME` | Android config directory | Location of fallback `debug.keystore` (defaults to `~/.android`) |

### Android signing

Set all three variables for the build you're signing. The password passes
through an `env:` reference. See [Android signing](/configuration/android#signing)
for keystore priority.

| Value | Release build |
| --- | --- |
| Keystore path | `GODOT_ANDROID_KEYSTORE_RELEASE_PATH` |
| Key alias | `GODOT_ANDROID_KEYSTORE_RELEASE_USER` |
| Password | `GODOT_ANDROID_KEYSTORE_RELEASE_PASSWORD` |

| Value | Debug build |
| --- | --- |
| Keystore path | `GODOT_ANDROID_KEYSTORE_DEBUG_PATH` |
| Key alias | `GODOT_ANDROID_KEYSTORE_DEBUG_USER` |
| Password | `GODOT_ANDROID_KEYSTORE_DEBUG_PASSWORD` |
