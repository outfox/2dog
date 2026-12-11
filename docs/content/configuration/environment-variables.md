---
title: Environment Variables
description: "Environment variables for 2dog debugging, diagnostics, CLI output, assembly loading, and Android builds."
tagline: "Learn which environment variables help you debug and diagnose 2dog."
---

# Environment Variables

Diagnostic switches are off when unset.

## Debugging and diagnostics

| Variable | Value | Effect |
| --- | --- | --- |
| `GODOT4` | Path to .NET-enabled Godot executable | Used by the generated VS Code C# launch config and checked by `2dog doctor`. On Windows, point to the main `mono` executable, not `_console.exe` |
| `TWODOG_LIFECYCLE_LOG` | Log file path | Traces window activation, minimize/restore messages, Godot window signals, and a 1 Hz engine-loop heartbeat (Windows windowed hosts) |
| `TWODOG_GODOT_LOG_DIR` | Directory path | Enables verbose native Godot logs for xUnit/NUnit fixtures, writing `godot-<pid>-<fixture>.log` per fixture (creates directory if missing) |
| `TWODOG_AVALONIA_DIAG` | `1` (exact) | Prints Avalonia GPU presentation (`2DOG_GPU:`) and Linux EGL interop (`2DOG_EGL:`) diagnostics to stdout; needs `OutputType=Exe` on Windows |

Resource import and pack export use the packaged editor by default, ignoring `GODOT4` and `GODOT_EDITOR`. Set the [`GodotEditor` MSBuild property](/import-tool#properties) to override it. Give each process its own `TWODOG_LIFECYCLE_LOG` path; it appends and flushes every second even while the engine thread is stalled.

```bash
TWODOG_LIFECYCLE_LOG=./window-lifecycle.log dotnet run --project MyGame.2dog
TWODOG_GODOT_LOG_DIR=./godot-logs dotnet test MyGame.xunit
```

## CLI output and automation

Applies to the [`2dog` CLI](/dnx-2dog):

| Variable | Enabling value | Effect |
| --- | --- | --- |
| `TWODOG_ACCESSIBLE` | Any non-empty value except `0` or `false` | Numbered prompts and static progress instead of lists/spinners (same as `--accessible`) |
| `NO_COLOR` | Any non-empty value, including `0` | Disables colors (same as `--no-color`) |
| `CLICOLOR_FORCE`, `FORCE_COLOR` | Any non-empty value except `0` or `false` | Forces colors on redirected output; overridden by `NO_COLOR`, `--no-color`, and plain mode |
| `TERM` | `dumb` (case-insensitive) | Plain output without ANSI sequences and accessible prompts (same as `--plain`) |
| `CI` | Any non-empty value except `0` or `false` | Disables interactive prompts and animated progress |

`false` is case-insensitive. The CLI also treats `GITHUB_ACTIONS`, `TF_BUILD`, `GITLAB_CI`, `TEAMCITY_VERSION`, `BUILD_NUMBER`, `JENKINS_URL`, `BUILDKITE`, `CIRCLECI`, `TRAVIS`, and `APPVEYOR` as CI switches using the same rule.

## Godot assembly paths

`GODOTSHARP_DIR` (directory of `GodotPlugins.dll`), `GODOT_TOOLS_DIR`, and `GODOT_PROJECT_ASSEMBLY_DIR` locate Godot's managed assemblies. Leave them unset – 2dog configures them per host and [`2dog doctor`](/cli/doctor) flags stray overrides as `env.overrides`. Use [`Engine.ProjectAssemblyDir`](/api/engine#projectassemblydir) for custom game assembly paths.

## .NET and Android tooling

| Variable | Value | Effect |
| --- | --- | --- |
| `DOTNET_HOST_PATH`, `DOTNET_ROOT`, `PATH` | See [.NET environment variables](https://learn.microsoft.com/dotnet/core/tools/dotnet-environment-variables) | Search order the CLI uses to locate `dotnet` for child commands |
| `AndroidSdkDirectory` | Android SDK path | First explicit SDK location checked by `2dog new`, `add` (Android/MAUI), and `doctor`, and used by .NET for Android |
| `ANDROID_HOME`, `ANDROID_SDK_ROOT` | Android SDK path | Fallback SDK locations checked in order; see [Android environment variables](https://developer.android.com/tools/variables) |
| `ANDROID_USER_HOME` | Android config directory | Location of fallback `debug.keystore` (defaults to `~/.android`) |

For Android signing, set all three variables in a row together (passwords are passed via `env:` references; see [Android signing](/configuration/android#signing) for precedence):

| Build variant | Keystore path | Key alias | Keystore/key password |
| --- | --- | --- | --- |
| Debug | `GODOT_ANDROID_KEYSTORE_DEBUG_PATH` | `GODOT_ANDROID_KEYSTORE_DEBUG_USER` | `GODOT_ANDROID_KEYSTORE_DEBUG_PASSWORD` |
| Release | `GODOT_ANDROID_KEYSTORE_RELEASE_PATH` | `GODOT_ANDROID_KEYSTORE_RELEASE_USER` | `GODOT_ANDROID_KEYSTORE_RELEASE_PASSWORD` |
