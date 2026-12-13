---
title: dnx 2dog
description: "Reference for the 2dog command-line tool: installation, commands, host flags, global and output options, exit codes, version pinning."
tagline: "Learn how to install and use the 2dog command-line tool."
---

# `dnx 2dog`

`2dog` scaffolds .NET host projects around a Godot project, checks and repairs setup issues, and updates 2dog packages. Invoke it on demand with `dnx` (shorthand for `dotnet tool execute`) or install it globally.

![Illus. Moritz Voss: a white anthro dog in a hacker hoodie getting pulled on the leash by their blue robot dog](img/2dog-terminal.png)

Your project directory remains the solution root; added hosts live in nested folders that Godot ignores.

## Installation

```bash
dnx 2dog add                  # run latest from nuget.org
dotnet tool install -g 2dog   # or install globally
```

`2dog` creates files and edits `*.csproj`, `project.godot`, the solution, and `Directory.Build.props` in place. Only two operations rename files, and both prompt first:

- `.sln` to `.slnx` migration (backs up the original to `.sln.old`)
- [`--rename`](/known-issues/spaced-project-names) (renames a spaced .NET project, its `.csproj`, and `assembly_name`)

The CLI ships as [`2dog`](https://www.nuget.org/packages/2dog/); the `dotnet new` template ships separately as [`2dog.templates`](https://www.nuget.org/packages/2dog.templates/).

## Commands

| Command | Description |
|---------|-------------|
| [`2dog new`](/cli/new) | Create a Godot project with 2dog hosts |
| [`2dog add`](/cli/add) | Add hosts to an existing Godot project |
| [`2dog doctor`](/cli/doctor) | Check the project and machine, apply fixes, explain logs |
| [`2dog update`](/cli/update) | Align the project's 2dog packages with this tool's versions |
| [`2dog pack`](/cli/pack) | Inspect exported `.pck` files |
| [`2dog repl`](/cli/repl) | Attach to a running REPL host or execute code from scripts and agents |
| [`2dog skill`](/cli/skill) | Write the REPL working guide for coding agents |
| [`2dog version`](/cli/version) | Print tool and package versions |
| [`2dog help`](/cli/help) | Show usage or help for one verb |

Running `2dog` with no verb prints version info and usage. On an interactive terminal, `new`, `add`, and `doctor` prompt when flags leave choices open; passing host flags skips the host wizard. Before `dotnet restore`, `new` and `add` can offer to install missing workloads (`wasm-tools`, `android`) for newly selected hosts. `--yes`, `--no-restore`, pipes, and CI skip offers; `--dry-run` never checks or installs workloads. Use `--install-wasm-tools` or `--install-android-workload` to install unattended, or `dnx 2dog update --update-workloads` to update installed workloads. If `dotnet restore` fails, `new` and `add` keep created files, explain recognized errors, and exit `2`.

## Host flags

`new` and `add` accept one flag per host with an optional folder name; repeat a flag to add another host of the same kind. Only `--generic` and `--web` are in the default unattended set; all other hosts (including tests) are opt-in.

| Option | Description |
|--------|-------------|
| `--generic [folder]` | [Generic .NET host](/hosts/generic) with your own `Main()` |
| `--editor [folder]` | [Editor host](/hosts/editor) that always opens the Godot editor |
| `--web [folder]` | [Web host](/hosts/web) |
| `--webxr [folder]` | [WebXR host](/hosts/webxr) |
| `--xunit [folder]` | [xUnit test project](/hosts/xunit) |
| `--gdunit [folder]` | [GdUnit GDScript test project](/hosts/gdunit) |
| `--nunit [folder]` | [NUnit test project](/hosts/nunit) |
| `--repl [folder]` | [C# REPL host](/hosts/repl) |
| `--winforms [folder]` | [WinForms host](/hosts/winforms); Windows-only |
| `--winui [folder]` | [WinUI 3 host](/hosts/winui); builds only on Windows |
| `--avalonia [folder]` | [Avalonia host](/hosts/avalonia) |
| `--qt [folder]` | [Qt Quick host](/hosts/qt); needs CMake, Ninja, and a C++ toolchain |
| `--blazor [folder]` | [Blazor Web App host](/hosts/blazor); needs `wasm-tools` |
| `--maui [folder]` | [MAUI host](/hosts/maui); Windows, Android, and iOS; needs MAUI workloads |
| `--android [folder]` | [Android host](/hosts/android); experimental, needs `android` workload |
| `--ios [folder]` | [iOS host](/hosts/ios); experimental, needs `ios` workload and a Mac with Xcode |
| `--no-<host>` | Exclude a default host (such as `--no-generic`, `--no-web`) |

## Build options

Shared flags for `new` and `add` (`--dotnet` applies to `new` and `update`):

| Option | Description |
|--------|-------------|
| `--double-precision [true\|false]` | Use matching `.double` engine, bindings, and native packages across the game and all hosts |
| `--web-threads [true\|false]` | Enable experimental multithreading for Web and Blazor hosts created in this run |
| `--dotnet <10\|11>` | `new`: target .NET 10 (default) or .NET 11; `update`: move the game and all hosts |

Defaults for new projects: single precision, single-threaded web builds, and .NET 10. Omitting `--double-precision` in `add` preserves the project's setting; pass `false` to disable. New hosts match the game's .NET version. Double precision requires a matching double-precision Godot editor. `WasmEnableThreads` is per host in each Web/Blazor `.csproj`; threaded builds require `Cross-Origin-Opener-Policy: same-origin` and `Cross-Origin-Embedder-Policy: require-corp` headers (see [web multithreading](/hosts/web#multithreading)).

## Global options

Valid with every verb, before or after the verb (`2dog --json add`):

| Option | Description |
|--------|-------------|
| `-y, --yes` | Do not prompt; use flags and defaults (also `--non-interactive`, `--no-input`) |
| `-h, --help` | Show help, or help for the named verb |
| `--version` | Print tool and package versions when installed globally; under `dnx`, use `dnx 2dog version` (`dnx` consumes `--version` itself) |

Pass option values with a space or `=` (`--name Foo`, `--name=Foo`). `--` ends option parsing. Mistyped verbs and options suggest corrections.

## Output

| Option | Description |
|--------|-------------|
| `--json` | Single JSON document on stdout, nothing on stderr, even on failure (`"ok": false`); implies `--yes` |
| `-q, --quiet` | Results and problems only: no header, plan, progress, or next steps |
| `--plain` | No color, no cursor movement, ASCII markers (also `TERM=dumb`) |
| `--no-color` | No color; keeps cursor movement (also `NO_COLOR`) |
| `--accessible` | Numbered yes/no prompts instead of lists, no spinners (also `TWODOG_ACCESSIBLE=1`) |
| `-v, --verbose` | Extra diagnostics on stderr: subprocess commands, output, and stack traces |

Reports go to stdout; diagnostics (`error:`, `warning:`, `note:`, `hint:`, `verbose:`, spinners) go to stderr, so `dnx 2dog add --json | jq .` and `dnx 2dog doctor 2>errors.log` work cleanly. Pipes and CI disable prompts and animations, use ASCII markers, and log defaults with `note:`. See [CLI environment variables](/configuration/environment-variables#cli-output-and-automation) for CI detection and color overrides.

## Exit codes

| Code | Meaning |
|------|---------|
| `0` | Success, including `--dry-run`, "Nothing to do", and a declined plan |
| `1` | Usage error: unknown option or verb, missing value, or wrong argument count |
| `2` | Tool error: invalid project state, I/O or XML failure, failed subprocess (including restore), or unexpected exception (`--verbose` adds the stack trace) |
| `3` | `doctor`: findings remain (warnings too under `--strict`), `--build` failed, or `--log` found a problem; `repl exec`: submission failed |
| `124` | `repl exec`: `--timeout` expired or host did not answer |
| `130` | Canceled by Ctrl+C or REPL session closure |

## Versions

See [Pinning a tool version](/cli/pinning) to run a specific release, handle Godot prereleases, or pin project package versions.
